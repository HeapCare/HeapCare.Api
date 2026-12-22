using HeapCare.Application.Billing;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService
{
    public async Task<BillingResult<DailyCollectionReportDto>> GetDailyCollectionAsync(
        Guid hospitalId, DateOnly businessDate, string timeZoneId, CancellationToken ct)
    {
        if (!HasHospitalWideScope(BillingPermissions.ReportRead, hospitalId))
            return BillingResult<DailyCollectionReportDto>.Failure("Hospital not found.", 404);
        var tz = ResolveTimeZone(timeZoneId);
        if (tz.Error is not null)
            return BillingResult<DailyCollectionReportDto>.Failure(tz.Error, 400);

        var zone = tz.Zone!;
        var startLocal = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var endLocal = businessDate.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(startLocal, zone), TimeSpan.Zero);
        var endUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(endLocal, zone), TimeSpan.Zero);
        var payments = await db.BillingPayments.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.PaidAtUtc >= startUtc && x.PaidAtUtc < endUtc)
            .GroupBy(x => x.Method)
            .Select(g => new { Method = g.Key, Total = g.Sum(x => x.Amount), Count = g.Count() })
            .ToListAsync(ct);
        var byMethod = payments.ToDictionary(x => x.Method, x => x.Total);
        return BillingResult<DailyCollectionReportDto>.Success(new(
            businessDate, timeZoneId, payments.Sum(x => x.Total), byMethod, payments.Sum(x => x.Count)));
    }

    public async Task<BillingResult<BillingReconciliationBatchDto>> OpenReconciliationBatchAsync(
        Guid hospitalId, ReconciliationBatchOpenInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingReconciliationBatchDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || input is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Hospital and reconciliation window are required.", 400);

        if (input.DepartmentId is Guid deptId)
        {
            if (deptId == Guid.Empty ||
                !roleAssignmentContext.CanManageDepartment(BillingPermissions.ReconciliationManage, hospitalId, deptId))
                return BillingResult<BillingReconciliationBatchDto>.Failure("Department not found.", 404);
            if (!await db.Departments.AsNoTracking().AnyAsync(x => x.Id == deptId && x.HospitalId == hospitalId, ct))
                return BillingResult<BillingReconciliationBatchDto>.Failure("Department not found.", 404);
        }
        else if (!roleAssignmentContext.CanManageHospital(BillingPermissions.ReconciliationManage, hospitalId))
        {
            return BillingResult<BillingReconciliationBatchDto>.Failure("Hospital not found.", 404);
        }

        var tz = ResolveTimeZone(input.TimeZoneId);
        if (tz.Error is not null)
            return BillingResult<BillingReconciliationBatchDto>.Failure(tz.Error, 400);

        var shiftLabel = NormalizeOptionalText(input.ShiftLabel, 40);
        if (shiftLabel is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Shift label of 1 to 40 characters is required.", 400);

        if (input.WindowEndUtc <= input.WindowStartUtc)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation WindowEndUtc must be after WindowStartUtc.", 400);

        var expected = await ComputeExpectedTotalsAsync(
            hospitalId, input.DepartmentId, input.WindowStartUtc, input.WindowEndUtc, ct);

        var now = DateTimeOffset.UtcNow;
        var batch = new BillingReconciliationBatch
        {
            HospitalId = hospitalId,
            DepartmentId = input.DepartmentId,
            BatchNumber = string.Empty,
            BusinessDate = input.BusinessDate,
            TimeZoneId = input.TimeZoneId.Trim(),
            ShiftLabel = shiftLabel,
            WindowStartUtc = input.WindowStartUtc,
            WindowEndUtc = input.WindowEndUtc,
            ExpectedCash = expected.Cash,
            ExpectedUpi = expected.Upi,
            ExpectedCard = expected.Card,
            ExpectedBankTransfer = expected.BankTransfer,
            ExpectedRefundsOut = expected.RefundsOut,
            ExpectedNetTotal = expected.NetTotal,
            CountedCash = 0m,
            CountedUpi = 0m,
            CountedCard = 0m,
            CountedBankTransfer = 0m,
            CountedNetTotal = 0m,
            VarianceAmount = decimal.Round(0m - expected.NetTotal, 2, MidpointRounding.AwayFromZero),
            Status = ReconciliationStatuses.Open,
            OpenedByIssuer = ActorIssuer!,
            OpenedBySubject = ActorSubject!,
            OpenedAtUtc = now
        };
        batch.BatchNumber = $"REC-{input.BusinessDate:yyyyMMdd}-{batch.Id.ToString("N")[..8].ToUpperInvariant()}";

        db.BillingReconciliationBatches.Add(batch);
        await db.SaveChangesAsync(ct);

        return BillingResult<BillingReconciliationBatchDto>.Success(ToDto(batch));
    }

    public async Task<BillingResult<BillingReconciliationBatchPage>> ListReconciliationBatchesAsync(
        Guid hospitalId, DateOnly? businessDate, string? status, int page, int pageSize, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<BillingReconciliationBatchPage>.Failure("Hospital not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ReconciliationRead)
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ReconciliationManage))
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ReportRead))
            .Distinct()
            .ToArray();

        var hasHospitalScope = authorizedScopes.Any(s =>
            s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId));
        var authorizedDepts = authorizedScopes
            .Where(s => s.ScopeType == OrganizationScopeTypes.Department && s.HospitalId == hospitalId && s.DepartmentId.HasValue)
            .Select(s => s.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<BillingReconciliationBatchPage>.Failure("Hospital not found.", 404);

        if (!string.IsNullOrWhiteSpace(status) && !ReconciliationStatuses.IsSupported(status.Trim()))
            return BillingResult<BillingReconciliationBatchPage>.Failure("Reconciliation status filter is invalid.", 400);

        page = Math.Clamp(page, 1, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.BillingReconciliationBatches.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId);
        if (!hasHospitalScope)
            query = query.Where(x => x.DepartmentId.HasValue && authorizedDepts.Contains(x.DepartmentId.Value));

        if (businessDate.HasValue)
            query = query.Where(x => x.BusinessDate == businessDate.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.BusinessDate)
            .ThenByDescending(x => x.OpenedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return BillingResult<BillingReconciliationBatchPage>.Success(
            new BillingReconciliationBatchPage(items.Select(ToDto).ToArray(), page, pageSize, total));
    }

    public async Task<BillingResult<BillingReconciliationBatchDto>> GetReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || batchId == Guid.Empty)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        var batch = await db.BillingReconciliationBatches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == batchId && x.HospitalId == hospitalId, ct);
        if (batch is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        var canRead = batch.DepartmentId is Guid deptId
            ? (roleAssignmentContext.CanAccessDepartment(BillingPermissions.ReconciliationRead, hospitalId, deptId) ||
               roleAssignmentContext.CanAccessDepartment(BillingPermissions.ReconciliationManage, hospitalId, deptId) ||
               roleAssignmentContext.CanAccessDepartment(BillingPermissions.ReportRead, hospitalId, deptId))
            : (HasHospitalWideScope(BillingPermissions.ReconciliationRead, hospitalId) ||
               HasHospitalWideScope(BillingPermissions.ReconciliationManage, hospitalId) ||
               HasHospitalWideScope(BillingPermissions.ReportRead, hospitalId));

        if (!canRead)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        return BillingResult<BillingReconciliationBatchDto>.Success(ToDto(batch));
    }

    public async Task<BillingResult<BillingReconciliationBatchDto>> SubmitReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, ReconciliationBatchSubmitInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingReconciliationBatchDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || batchId == Guid.Empty || input is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        if (!BillingCalculations.HasValidCurrencyScale(input.CountedCash) ||
            !BillingCalculations.HasValidCurrencyScale(input.CountedUpi) ||
            !BillingCalculations.HasValidCurrencyScale(input.CountedCard) ||
            !BillingCalculations.HasValidCurrencyScale(input.CountedBankTransfer))
            return BillingResult<BillingReconciliationBatchDto>.Failure("Counted totals must be non-negative with at most two decimal places.", 400);

        if (input.VarianceNotes?.Trim().Length > 500)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Variance notes must be at most 500 characters.", 400);

        var batchLock = $"billing-reconcile:{db.CurrentTenantId}:{batchId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({batchLock}, 0))", ct);

        var batch = await db.BillingReconciliationBatches
            .FirstOrDefaultAsync(x => x.Id == batchId && x.HospitalId == hospitalId, ct);
        if (batch is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        var canManage = batch.DepartmentId is Guid deptId
            ? roleAssignmentContext.CanManageDepartment(BillingPermissions.ReconciliationManage, hospitalId, deptId)
            : roleAssignmentContext.CanManageHospital(BillingPermissions.ReconciliationManage, hospitalId);
        if (!canManage)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        if (batch.Status != ReconciliationStatuses.Open)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Only open reconciliation batches can be submitted.", 409);

        var expected = await ComputeExpectedTotalsAsync(
            hospitalId, batch.DepartmentId, batch.WindowStartUtc, batch.WindowEndUtc, ct);

        var countedNet = decimal.Round(
            input.CountedCash + input.CountedUpi + input.CountedCard + input.CountedBankTransfer,
            2, MidpointRounding.AwayFromZero);
        var variance = BillingCalculations.ComputeReconciliationVariance(
            expected.Cash, expected.Upi, expected.Card, expected.BankTransfer, expected.RefundsOut,
            input.CountedCash, input.CountedUpi, input.CountedCard, input.CountedBankTransfer);

        var varianceNotes = NormalizeOptionalText(input.VarianceNotes, 500);
        if (variance != 0m && varianceNotes is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Variance notes are required whenever counted totals differ from expected totals.", 400);

        batch.ExpectedCash = expected.Cash;
        batch.ExpectedUpi = expected.Upi;
        batch.ExpectedCard = expected.Card;
        batch.ExpectedBankTransfer = expected.BankTransfer;
        batch.ExpectedRefundsOut = expected.RefundsOut;
        batch.ExpectedNetTotal = expected.NetTotal;
        batch.CountedCash = input.CountedCash;
        batch.CountedUpi = input.CountedUpi;
        batch.CountedCard = input.CountedCard;
        batch.CountedBankTransfer = input.CountedBankTransfer;
        batch.CountedNetTotal = countedNet;
        batch.VarianceAmount = variance;
        batch.VarianceNotes = varianceNotes;
        batch.Status = ReconciliationStatuses.Submitted;
        batch.SubmittedByIssuer = ActorIssuer;
        batch.SubmittedBySubject = ActorSubject;
        batch.SubmittedAtUtc = DateTimeOffset.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<BillingReconciliationBatchDto>.Failure("The reconciliation batch changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<BillingReconciliationBatchDto>.Success(ToDto(batch));
    }

    public async Task<BillingResult<BillingReconciliationBatchDto>> ReviewReconciliationBatchAsync(
        Guid hospitalId, Guid batchId, ReconciliationBatchReviewInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingReconciliationBatchDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || batchId == Guid.Empty || input is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        if (input.ReviewNotes?.Trim().Length > 500)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Review notes must be at most 500 characters.", 400);
        if (!input.ApproveAndClose && string.IsNullOrWhiteSpace(input.ReviewNotes))
            return BillingResult<BillingReconciliationBatchDto>.Failure("Review notes are required when returning a reconciliation batch.", 400);

        var batchLock = $"billing-reconcile:{db.CurrentTenantId}:{batchId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({batchLock}, 0))", ct);

        var batch = await db.BillingReconciliationBatches
            .FirstOrDefaultAsync(x => x.Id == batchId && x.HospitalId == hospitalId, ct);
        if (batch is null)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        var canManage = batch.DepartmentId is Guid deptId
            ? roleAssignmentContext.CanManageDepartment(BillingPermissions.ReconciliationManage, hospitalId, deptId)
            : roleAssignmentContext.CanManageHospital(BillingPermissions.ReconciliationManage, hospitalId);
        if (!canManage)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Reconciliation batch not found.", 404);

        if (batch.Status != ReconciliationStatuses.Submitted)
            return BillingResult<BillingReconciliationBatchDto>.Failure("Only submitted reconciliation batches can be reviewed.", 409);

        if (SameActor(batch.SubmittedByIssuer, batch.SubmittedBySubject))
            return BillingResult<BillingReconciliationBatchDto>.Failure("Maker-checker policy prohibits approving your own submitted shift reconciliation.", 403);

        var now = DateTimeOffset.UtcNow;
        batch.ReviewedByIssuer = ActorIssuer;
        batch.ReviewedBySubject = ActorSubject;
        batch.ReviewedAtUtc = now;
        batch.ReviewNotes = NormalizeOptionalText(input.ReviewNotes, 500);

        if (input.ApproveAndClose)
        {
            batch.Status = ReconciliationStatuses.Closed;
            batch.ClosedAtUtc = now;
        }
        else
        {
            batch.Status = ReconciliationStatuses.Open;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<BillingReconciliationBatchDto>.Failure("The reconciliation batch changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<BillingReconciliationBatchDto>.Success(ToDto(batch));
    }

    public async Task<BillingResult<DepartmentRevenueSummaryReportDto>> GetDepartmentRevenueSummaryAsync(
        Guid hospitalId, DateOnly fromDate, DateOnly toDate, string timeZoneId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<DepartmentRevenueSummaryReportDto>.Failure("Hospital not found.", 404);

        if (fromDate == default || toDate == default || toDate < fromDate)
            return BillingResult<DepartmentRevenueSummaryReportDto>.Failure("Valid FromDate and ToDate (ToDate >= FromDate) are required.", 400);

        var tz = ResolveTimeZone(string.IsNullOrWhiteSpace(timeZoneId) ? "Asia/Kolkata" : timeZoneId);
        if (tz.Error is not null)
            return BillingResult<DepartmentRevenueSummaryReportDto>.Failure(tz.Error, 400);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ReportRead)
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.ReconciliationRead))
            .Distinct()
            .ToArray();

        var hasHospitalScope = authorizedScopes.Any(s =>
            s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId));
        var authorizedDepts = authorizedScopes
            .Where(s => s.ScopeType == OrganizationScopeTypes.Department && s.HospitalId == hospitalId && s.DepartmentId.HasValue)
            .Select(s => s.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<DepartmentRevenueSummaryReportDto>.Failure("Hospital not found.", 404);

        var zone = tz.Zone!;
        var startLocal = fromDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var endLocal = toDate.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(startLocal, zone), TimeSpan.Zero);
        var endUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(endLocal, zone), TimeSpan.Zero);

        var deptQuery = db.Departments.AsNoTracking().Where(d => d.HospitalId == hospitalId);
        if (!hasHospitalScope)
            deptQuery = deptQuery.Where(d => authorizedDepts.Contains(d.Id));
        var departments = await deptQuery.OrderBy(d => d.Name).ToListAsync(ct);

        var allowedDeptIds = departments.Select(d => d.Id).ToArray();

        var invoices = await db.BillingInvoices.AsNoTracking()
            .Where(i => i.HospitalId == hospitalId &&
                        allowedDeptIds.Contains(i.DepartmentId) &&
                        i.IssuedAtUtc >= startUtc && i.IssuedAtUtc < endUtc)
            .ToListAsync(ct);

        var invoiceIds = invoices.Select(i => i.Id).ToArray();
        var paymentsByInvoice = invoiceIds.Length == 0
            ? new Dictionary<Guid, decimal>()
            : await db.BillingPayments.AsNoTracking()
                .Where(p => p.HospitalId == hospitalId && invoiceIds.Contains(p.InvoiceId))
                .GroupBy(p => p.InvoiceId)
                .Select(g => new { InvoiceId = g.Key, Total = g.Sum(x => x.Amount) })
                .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, ct);

        var refundsByInvoice = invoiceIds.Length == 0
            ? new List<(Guid InvoiceId, string DocumentType, decimal Total)>()
            : (await db.BillingRefundRequests.AsNoTracking()
                .Where(r => r.HospitalId == hospitalId && invoiceIds.Contains(r.InvoiceId) && r.Status == RefundRequestStatuses.Settled)
                .GroupBy(r => new { r.InvoiceId, r.DocumentType })
                .Select(g => new { g.Key.InvoiceId, g.Key.DocumentType, Total = g.Sum(x => x.Amount) })
                .ToListAsync(ct))
                .Select(x => (x.InvoiceId, x.DocumentType, x.Total))
                .ToList();

        var pendingChargesByDept = await db.PatientBillingCharges.AsNoTracking()
            .Where(c => c.HospitalId == hospitalId &&
                        allowedDeptIds.Contains(c.DepartmentId) &&
                        c.Status == BillingChargeStatuses.Pending &&
                        c.CapturedAtUtc >= startUtc && c.CapturedAtUtc < endUtc)
            .GroupBy(c => c.DepartmentId)
            .Select(g => new { DepartmentId = g.Key, Total = g.Sum(x => x.NetAmount) })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Total, ct);

        var summaries = departments.Select(dept =>
        {
            var deptInvoices = invoices.Where(i => i.DepartmentId == dept.Id).ToArray();
            var gross = deptInvoices.Sum(i => i.Subtotal);
            var discounts = deptInvoices.Sum(i => i.DiscountTotal);
            var tax = deptInvoices.Sum(i => i.ProvisionalTaxTotal);
            var net = deptInvoices.Sum(i => i.NetTotal);
            var grossPaid = deptInvoices.Sum(i => paymentsByInvoice.GetValueOrDefault(i.Id, 0m));
            var refunded = deptInvoices.Sum(i => refundsByInvoice
                .FirstOrDefault(r => r.InvoiceId == i.Id && r.DocumentType == RefundDocumentTypes.Refund).Total);
            var credited = deptInvoices.Sum(i => refundsByInvoice
                .FirstOrDefault(r => r.InvoiceId == i.Id && r.DocumentType == RefundDocumentTypes.CreditNote).Total);
            var collected = grossPaid - refunded;
            var outstanding = deptInvoices.Sum(i =>
            {
                var p = paymentsByInvoice.GetValueOrDefault(i.Id, 0m);
                var r = refundsByInvoice.FirstOrDefault(x => x.InvoiceId == i.Id && x.DocumentType == RefundDocumentTypes.Refund).Total;
                var c = refundsByInvoice.FirstOrDefault(x => x.InvoiceId == i.Id && x.DocumentType == RefundDocumentTypes.CreditNote).Total;
                return BillingCalculations.ComputeBalanceDue(i.NetTotal, p, r, c);
            });
            var pendingCharges = pendingChargesByDept.GetValueOrDefault(dept.Id, 0m);

            return new DepartmentRevenueSummaryItemDto(
                dept.Id, dept.Code ?? string.Empty, dept.Name, deptInvoices.Length,
                gross, discounts, tax, net, collected, refunded, credited, pendingCharges, outstanding);
        }).ToArray();

        return BillingResult<DepartmentRevenueSummaryReportDto>.Success(new DepartmentRevenueSummaryReportDto(
            hospitalId, fromDate, toDate, timeZoneId,
            summaries.Sum(s => s.NetBilled),
            summaries.Sum(s => s.CollectedAmount),
            summaries.Sum(s => s.RefundedAmount),
            summaries.Sum(s => s.OutstandingBalance),
            summaries));
    }

    private async Task<(decimal Cash, decimal Upi, decimal Card, decimal BankTransfer, decimal RefundsOut, decimal NetTotal)> ComputeExpectedTotalsAsync(
        Guid hospitalId, Guid? departmentId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct)
    {
        var invoicePaymentQuery = db.BillingPayments.AsNoTracking()
            .Where(p => p.HospitalId == hospitalId && p.PaidAtUtc >= startUtc && p.PaidAtUtc < endUtc &&
                        p.Method != PaymentMethods.AdvanceAdjustment);

        if (departmentId is Guid deptId)
        {
            invoicePaymentQuery = invoicePaymentQuery.Where(p =>
                db.BillingInvoices.Any(i => i.Id == p.InvoiceId && i.HospitalId == hospitalId && i.DepartmentId == deptId));
        }

        var invoicePayments = await invoicePaymentQuery
            .GroupBy(p => p.Method)
            .Select(g => new { Method = g.Key, Total = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        decimal cash = invoicePayments.FirstOrDefault(x => x.Method == PaymentMethods.Cash)?.Total ?? 0m;
        decimal upi = invoicePayments.FirstOrDefault(x => x.Method == PaymentMethods.Upi)?.Total ?? 0m;
        decimal card = invoicePayments.FirstOrDefault(x => x.Method == PaymentMethods.Card)?.Total ?? 0m;
        decimal bank = invoicePayments.FirstOrDefault(x => x.Method == PaymentMethods.BankTransfer)?.Total ?? 0m;

        // Include hospital-wide deposit collections & cash/UPI/card/bank refunds when batch is hospital-wide.
        decimal depositRefundsOut = 0m;
        if (!departmentId.HasValue)
        {
            var depositCollections = await db.PatientDepositTransactions.AsNoTracking()
                .Where(t => t.HospitalId == hospitalId &&
                            t.OccurredAtUtc >= startUtc && t.OccurredAtUtc < endUtc &&
                            t.TransactionType == DepositTransactionTypes.Collect &&
                            t.PaymentMethod != null &&
                            t.PaymentMethod != PaymentMethods.AdvanceAdjustment)
                .GroupBy(t => t.PaymentMethod!)
                .Select(g => new { Method = g.Key, Total = g.Sum(x => x.Amount) })
                .ToListAsync(ct);

            cash += depositCollections.FirstOrDefault(x => x.Method == PaymentMethods.Cash)?.Total ?? 0m;
            upi += depositCollections.FirstOrDefault(x => x.Method == PaymentMethods.Upi)?.Total ?? 0m;
            card += depositCollections.FirstOrDefault(x => x.Method == PaymentMethods.Card)?.Total ?? 0m;
            bank += depositCollections.FirstOrDefault(x => x.Method == PaymentMethods.BankTransfer)?.Total ?? 0m;

            depositRefundsOut = await db.PatientDepositTransactions.AsNoTracking()
                .Where(t => t.HospitalId == hospitalId &&
                            t.OccurredAtUtc >= startUtc && t.OccurredAtUtc < endUtc &&
                            t.TransactionType == DepositTransactionTypes.Refund)
                .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        }

        var invoiceRefundQuery = db.BillingRefundRequests.AsNoTracking()
            .Where(r => r.HospitalId == hospitalId &&
                        r.DocumentType == RefundDocumentTypes.Refund &&
                        r.Status == RefundRequestStatuses.Settled &&
                        r.SettledAtUtc >= startUtc && r.SettledAtUtc < endUtc &&
                        r.RefundMethod != RefundMethods.AdvanceWallet);
        if (departmentId is Guid rDept)
            invoiceRefundQuery = invoiceRefundQuery.Where(r => r.DepartmentId == rDept);

        var invoiceRefundsOut = await invoiceRefundQuery.SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var totalRefundsOut = decimal.Round(invoiceRefundsOut + depositRefundsOut, 2, MidpointRounding.AwayFromZero);
        var netTotal = decimal.Round(cash + upi + card + bank - totalRefundsOut, 2, MidpointRounding.AwayFromZero);

        return (cash, upi, card, bank, totalRefundsOut, netTotal);
    }

    private static BillingReconciliationBatchDto ToDto(BillingReconciliationBatch x) =>
        new(x.Id, x.HospitalId, x.DepartmentId, x.BatchNumber, x.BusinessDate, x.TimeZoneId,
            x.ShiftLabel, x.WindowStartUtc, x.WindowEndUtc, x.ExpectedCash, x.ExpectedUpi,
            x.ExpectedCard, x.ExpectedBankTransfer, x.ExpectedRefundsOut, x.ExpectedNetTotal,
            x.CountedCash, x.CountedUpi, x.CountedCard, x.CountedBankTransfer, x.CountedNetTotal,
            x.VarianceAmount, x.VarianceNotes, x.Status, x.OpenedBySubject, x.OpenedAtUtc,
            x.SubmittedBySubject, x.SubmittedAtUtc, x.ReviewedBySubject, x.ReviewedAtUtc,
            x.ReviewNotes, x.ClosedAtUtc);
}
