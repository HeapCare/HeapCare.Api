using HeapCare.Application.Billing;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService
{
    public async Task<BillingResult<BillingRefundRequestDto>> RequestRefundOrCreditNoteAsync(
        Guid hospitalId, Guid invoiceId, RefundRequestCreateInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingRefundRequestDto>.Failure("Validated actor identity is required.", 401);

        if (hospitalId == Guid.Empty || invoiceId == Guid.Empty || input is null)
            return BillingResult<BillingRefundRequestDto>.Failure("Invoice and refund request payload are required.", 400);

        var docType = input.DocumentType?.Trim() ?? string.Empty;
        if (!RefundDocumentTypes.IsSupported(docType))
            return BillingResult<BillingRefundRequestDto>.Failure("DocumentType must be Refund or CreditNote.", 400);

        if (!BillingCalculations.HasValidPositiveCurrencyScale(input.Amount))
            return BillingResult<BillingRefundRequestDto>.Failure("Amount must be positive with at most two decimal places.", 400);

        string? refundMethod = null;
        if (docType == RefundDocumentTypes.Refund)
        {
            refundMethod = input.RefundMethod?.Trim();
            if (string.IsNullOrWhiteSpace(refundMethod) || !RefundMethods.IsSupported(refundMethod))
                return BillingResult<BillingRefundRequestDto>.Failure("RefundMethod must be Cash, UPI, Card, BankTransfer or AdvanceWallet.", 400);
        }
        else if (!string.IsNullOrWhiteSpace(input.RefundMethod))
        {
            return BillingResult<BillingRefundRequestDto>.Failure("CreditNote requests must not specify RefundMethod.", 400);
        }

        var reason = NormalizeOptionalText(input.Reason, 300);
        if (reason is null)
            return BillingResult<BillingRefundRequestDto>.Failure("A reason of 1 to 300 characters is required.", 400);

        var refundLock = $"billing-invoice-refund:{db.CurrentTenantId}:{invoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({refundLock}, 0))", ct);

        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.RefundRequest, hospitalId, invoice.DepartmentId))
            return BillingResult<BillingRefundRequestDto>.Failure("Invoice not found.", 404);

        if (docType == RefundDocumentTypes.Refund)
        {
            var grossPaid = await db.BillingPayments.AsNoTracking()
                .Where(x => x.InvoiceId == invoice.Id)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            var committedRefunds = await db.BillingRefundRequests.AsNoTracking()
                .Where(x => x.InvoiceId == invoice.Id &&
                            x.DocumentType == RefundDocumentTypes.Refund &&
                            x.Status != RefundRequestStatuses.Rejected)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            var ceiling = BillingCalculations.ComputeRefundableCeiling(grossPaid, committedRefunds);
            if (input.Amount > ceiling)
                return BillingResult<BillingRefundRequestDto>.Failure(
                    $"Requested refund exceeds available refundable ceiling ({ceiling:F2}).", 409);
        }
        else
        {
            var committedCredits = await db.BillingRefundRequests.AsNoTracking()
                .Where(x => x.InvoiceId == invoice.Id &&
                            x.DocumentType == RefundDocumentTypes.CreditNote &&
                            x.Status != RefundRequestStatuses.Rejected)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            var ceiling = BillingCalculations.ComputeCreditNoteCeiling(invoice.NetTotal, committedCredits);
            if (input.Amount > ceiling)
                return BillingResult<BillingRefundRequestDto>.Failure(
                    $"Requested credit note exceeds invoice creditable balance ({ceiling:F2}).", 409);
        }

        var now = DateTimeOffset.UtcNow;
        var entity = new BillingRefundRequest
        {
            HospitalId = hospitalId,
            DepartmentId = invoice.DepartmentId,
            InvoiceId = invoice.Id,
            PatientId = invoice.PatientId,
            RequestNumber = string.Empty,
            DocumentType = docType,
            Amount = input.Amount,
            RefundMethod = refundMethod,
            Reason = reason,
            Status = RefundRequestStatuses.Requested,
            RequestedByIssuer = ActorIssuer!,
            RequestedBySubject = ActorSubject!,
            RequestedAtUtc = now
        };
        entity.RequestNumber = $"{(docType == RefundDocumentTypes.CreditNote ? "CNR" : "RFD")}-{now:yyyyMMdd}-{entity.Id.ToString("N")[..8].ToUpperInvariant()}";

        db.BillingRefundRequests.Add(entity);
        await db.SaveChangesAsync(ct);

        return BillingResult<BillingRefundRequestDto>.Success(ToDto(entity, invoice.InvoiceNumber));
    }

    public async Task<BillingResult<BillingRefundRequestPage>> ListRefundRequestsAsync(
        Guid hospitalId, Guid? departmentId, Guid? invoiceId, string? status, string? documentType,
        int page, int pageSize, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<BillingRefundRequestPage>.Failure("Hospital not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.RefundRead)
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.RefundRequest))
            .Concat(roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.RefundApprove))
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
            return BillingResult<BillingRefundRequestPage>.Failure("Hospital not found.", 404);

        if (departmentId is Guid reqDept &&
            (reqDept == Guid.Empty || (!hasHospitalScope && !authorizedDepts.Contains(reqDept))))
            return BillingResult<BillingRefundRequestPage>.Failure("Department not found.", 404);

        if (!string.IsNullOrWhiteSpace(status) && !RefundRequestStatuses.IsSupported(status.Trim()))
            return BillingResult<BillingRefundRequestPage>.Failure("Refund status filter is invalid.", 400);

        if (!string.IsNullOrWhiteSpace(documentType) && !RefundDocumentTypes.IsSupported(documentType.Trim()))
            return BillingResult<BillingRefundRequestPage>.Failure("DocumentType filter is invalid.", 400);

        page = Math.Clamp(page, 1, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId);
        if (departmentId is Guid deptFilter)
            query = query.Where(x => x.DepartmentId == deptFilter);
        else if (!hasHospitalScope)
            query = query.Where(x => authorizedDepts.Contains(x.DepartmentId));

        if (invoiceId is Guid invFilter && invFilter != Guid.Empty)
            query = query.Where(x => x.InvoiceId == invFilter);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }
        if (!string.IsNullOrWhiteSpace(documentType))
        {
            var dt = documentType.Trim();
            query = query.Where(x => x.DocumentType == dt);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .Join(db.BillingInvoices.AsNoTracking(),
                r => r.InvoiceId,
                i => i.Id,
                (r, i) => new { Request = r, i.InvoiceNumber })
            .OrderByDescending(x => x.Request.RequestedAtUtc)
            .ThenByDescending(x => x.Request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(x => ToDto(x.Request, x.InvoiceNumber)).ToArray();
        return BillingResult<BillingRefundRequestPage>.Success(new BillingRefundRequestPage(items, page, pageSize, total));
    }

    public async Task<BillingResult<BillingRefundRequestDto>> ReviewRefundRequestAsync(
        Guid hospitalId, Guid requestId, RefundRequestReviewInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingRefundRequestDto>.Failure("Validated actor identity is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty || input is null)
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);
        if (input.ReviewNotes?.Trim().Length > 300)
            return BillingResult<BillingRefundRequestDto>.Failure("Review notes must be at most 300 characters.", 400);
        if (!input.Approve && string.IsNullOrWhiteSpace(input.ReviewNotes))
            return BillingResult<BillingRefundRequestDto>.Failure("Review notes are required when rejecting a request.", 400);

        var reqHeader = await db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.Id == requestId && x.HospitalId == hospitalId)
            .Select(x => new { x.Id, x.InvoiceId, x.DepartmentId })
            .FirstOrDefaultAsync(ct);
        if (reqHeader is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.RefundApprove, hospitalId, reqHeader.DepartmentId))
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);

        var refundLock = $"billing-invoice-refund:{db.CurrentTenantId}:{reqHeader.InvoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({refundLock}, 0))", ct);

        var entity = await db.BillingRefundRequests
            .FirstOrDefaultAsync(x => x.Id == requestId && x.HospitalId == hospitalId, ct);
        if (entity is null)
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);

        if (entity.Status != RefundRequestStatuses.Requested)
            return BillingResult<BillingRefundRequestDto>.Failure("Only requested refunds or credit notes can be reviewed.", 409);

        // Strict Maker-Checker enforcement: requester cannot approve or reject their own request.
        if (SameActor(entity.RequestedByIssuer, entity.RequestedBySubject))
            return BillingResult<BillingRefundRequestDto>.Failure("Maker-checker policy prohibits reviewing your own refund or credit note request.", 403);

        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstAsync(x => x.Id == entity.InvoiceId, ct);

        if (input.Approve)
        {
            if (entity.DocumentType == RefundDocumentTypes.Refund)
            {
                var grossPaid = await db.BillingPayments.AsNoTracking()
                    .Where(x => x.InvoiceId == invoice.Id)
                    .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
                var alreadyApprovedOrSettled = await db.BillingRefundRequests.AsNoTracking()
                    .Where(x => x.InvoiceId == invoice.Id &&
                                x.Id != entity.Id &&
                                x.DocumentType == RefundDocumentTypes.Refund &&
                                (x.Status == RefundRequestStatuses.Approved || x.Status == RefundRequestStatuses.Settled))
                    .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
                var ceiling = BillingCalculations.ComputeRefundableCeiling(grossPaid, alreadyApprovedOrSettled);
                if (entity.Amount > ceiling)
                    return BillingResult<BillingRefundRequestDto>.Failure(
                        $"Refund exceeds remaining refundable ceiling ({ceiling:F2}).", 409);
            }
            else
            {
                var alreadyApprovedOrSettled = await db.BillingRefundRequests.AsNoTracking()
                    .Where(x => x.InvoiceId == invoice.Id &&
                                x.Id != entity.Id &&
                                x.DocumentType == RefundDocumentTypes.CreditNote &&
                                (x.Status == RefundRequestStatuses.Approved || x.Status == RefundRequestStatuses.Settled))
                    .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
                var ceiling = BillingCalculations.ComputeCreditNoteCeiling(invoice.NetTotal, alreadyApprovedOrSettled);
                if (entity.Amount > ceiling)
                    return BillingResult<BillingRefundRequestDto>.Failure(
                        $"Credit note exceeds remaining creditable balance ({ceiling:F2}).", 409);
            }

            entity.Status = RefundRequestStatuses.Approved;
            if (entity.DocumentType == RefundDocumentTypes.CreditNote)
            {
                entity.CreditNoteNumber = $"CN-{DateTimeOffset.UtcNow:yyyyMMdd}-{entity.Id.ToString("N")[..8].ToUpperInvariant()}";
            }
        }
        else
        {
            entity.Status = RefundRequestStatuses.Rejected;
        }

        entity.ReviewedByIssuer = ActorIssuer;
        entity.ReviewedBySubject = ActorSubject;
        entity.ReviewedAtUtc = DateTimeOffset.UtcNow;
        entity.ReviewNotes = NormalizeOptionalText(input.ReviewNotes, 300);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<BillingRefundRequestDto>.Failure("The refund request changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<BillingRefundRequestDto>.Success(ToDto(entity, invoice.InvoiceNumber));
    }

    public async Task<BillingResult<BillingRefundRequestDto>> SettleRefundRequestAsync(
        Guid hospitalId, Guid requestId, RefundRequestSettleInput input, CancellationToken ct)
    {
        if (!HasActor())
            return BillingResult<BillingRefundRequestDto>.Failure("Validated actor identity is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty)
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);
        if (input?.SettlementReference?.Trim().Length > 80)
            return BillingResult<BillingRefundRequestDto>.Failure("Settlement reference must be at most 80 characters.", 400);
        if (BillingCalculations.ContainsSensitivePaymentSecret(input?.SettlementReference))
            return BillingResult<BillingRefundRequestDto>.Failure("Settlement reference cannot contain full card numbers, CVV, PIN or raw UPI URIs.", 400);
        if (input?.IdempotencyKey?.Trim().Length > 80)
            return BillingResult<BillingRefundRequestDto>.Failure("Idempotency key must be at most 80 characters.", 400);

        var reqHeader = await db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.Id == requestId && x.HospitalId == hospitalId)
            .Select(x => new { x.Id, x.InvoiceId, x.DepartmentId, x.PatientId, x.RefundMethod })
            .FirstOrDefaultAsync(ct);
        if (reqHeader is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.RefundApprove, hospitalId, reqHeader.DepartmentId))
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);

        // Lock Deposit first (if AdvanceWallet refund), then Invoice refund lock, then Invoice payment lock.
        if (reqHeader.RefundMethod == RefundMethods.AdvanceWallet)
        {
            var depositLock = $"billing-deposit:{db.CurrentTenantId}:{hospitalId}:{reqHeader.PatientId}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({depositLock}, 0))", ct);
        }

        var refundLock = $"billing-invoice-refund:{db.CurrentTenantId}:{reqHeader.InvoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({refundLock}, 0))", ct);

        var payLock = $"billing-invoice-pay:{db.CurrentTenantId}:{reqHeader.InvoiceId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({payLock}, 0))", ct);

        var idemKey = NormalizeOptionalText(input?.IdempotencyKey, 80);
        if (idemKey is not null)
        {
            var already = await db.BillingRefundRequests.AsNoTracking()
                .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.SettlementIdempotencyKey == idemKey, ct);
            if (already is not null)
            {
                var invNumber = await db.BillingInvoices.AsNoTracking()
                    .Where(i => i.Id == already.InvoiceId)
                    .Select(i => i.InvoiceNumber)
                    .FirstAsync(ct);
                return BillingResult<BillingRefundRequestDto>.Success(ToDto(already, invNumber));
            }
        }

        var entity = await db.BillingRefundRequests
            .FirstOrDefaultAsync(x => x.Id == requestId && x.HospitalId == hospitalId, ct);
        if (entity is null)
            return BillingResult<BillingRefundRequestDto>.Failure("Refund request not found.", 404);

        if (entity.Status == RefundRequestStatuses.Settled)
        {
            var invNumber = await db.BillingInvoices.AsNoTracking()
                .Where(i => i.Id == entity.InvoiceId)
                .Select(i => i.InvoiceNumber)
                .FirstAsync(ct);
            return BillingResult<BillingRefundRequestDto>.Success(ToDto(entity, invNumber));
        }

        if (entity.Status != RefundRequestStatuses.Approved)
            return BillingResult<BillingRefundRequestDto>.Failure("Only approved requests can be settled.", 409);

        if (SameActor(entity.RequestedByIssuer, entity.RequestedBySubject))
            return BillingResult<BillingRefundRequestDto>.Failure("Maker-checker policy prohibits settling your own refund or credit note request.", 403);

        var invoice = await db.BillingInvoices
            .FirstAsync(x => x.Id == entity.InvoiceId && x.HospitalId == hospitalId, ct);

        var (grossPaid, settledRefunds, settledCredits) = await LoadInvoiceFinancialTotalsAsync(invoice.Id, ct);

        if (entity.DocumentType == RefundDocumentTypes.Refund)
        {
            var ceiling = BillingCalculations.ComputeRefundableCeiling(grossPaid, settledRefunds);
            if (entity.Amount > ceiling)
                return BillingResult<BillingRefundRequestDto>.Failure(
                    $"Refund settlement exceeds refundable paid balance ({ceiling:F2}).", 409);
            settledRefunds += entity.Amount;
        }
        else
        {
            var ceiling = BillingCalculations.ComputeCreditNoteCeiling(invoice.NetTotal, settledCredits);
            if (entity.Amount > ceiling)
                return BillingResult<BillingRefundRequestDto>.Failure(
                    $"Credit note settlement exceeds creditable balance ({ceiling:F2}).", 409);
            settledCredits += entity.Amount;
        }

        var now = DateTimeOffset.UtcNow;

        if (entity.DocumentType == RefundDocumentTypes.Refund && entity.RefundMethod == RefundMethods.AdvanceWallet)
        {
            var deposit = await db.PatientAdvanceDeposits
                .FirstOrDefaultAsync(x => x.HospitalId == hospitalId && x.PatientId == entity.PatientId, ct);
            if (deposit is null)
            {
                deposit = new PatientAdvanceDeposit
                {
                    HospitalId = hospitalId,
                    PatientId = entity.PatientId
                };
                db.PatientAdvanceDeposits.Add(deposit);
            }

            deposit.CurrentBalance = decimal.Round(deposit.CurrentBalance + entity.Amount, 2, MidpointRounding.AwayFromZero);
            deposit.TotalCollected = decimal.Round(deposit.TotalCollected + entity.Amount, 2, MidpointRounding.AwayFromZero);
            deposit.TransactionSequence = checked(deposit.TransactionSequence + 1);

            var depositTx = new PatientDepositTransaction
            {
                HospitalId = hospitalId,
                DepositId = deposit.Id,
                PatientId = entity.PatientId,
                TransactionType = DepositTransactionTypes.Collect,
                Amount = entity.Amount,
                BalanceAfter = deposit.CurrentBalance,
                PaymentMethod = PaymentMethods.AdvanceAdjustment,
                Reference = entity.RequestNumber,
                ReceiptNumber = string.Empty,
                InvoiceId = invoice.Id,
                ActorIssuer = ActorIssuer!,
                ActorSubject = ActorSubject!,
                OccurredAtUtc = now,
                Notes = $"Refund credited to advance wallet ({entity.RequestNumber})"
            };
            depositTx.ReceiptNumber = $"DEP-{now:yyyyMMdd}-{depositTx.Id.ToString("N")[..8].ToUpperInvariant()}";
            db.PatientDepositTransactions.Add(depositTx);
            entity.AdvanceDepositTransactionId = depositTx.Id;
        }

        entity.Status = RefundRequestStatuses.Settled;
        entity.SettlementReference = NormalizeOptionalText(input?.SettlementReference, 80);
        entity.SettlementIdempotencyKey = idemKey;
        entity.SettledByIssuer = ActorIssuer;
        entity.SettledBySubject = ActorSubject;
        entity.SettledAtUtc = now;

        invoice.RefundSequence = checked(invoice.RefundSequence + 1);
        invoice.Status = ComputeInvoiceSettlementStatus(invoice.NetTotal, grossPaid, settledRefunds, settledCredits);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<BillingRefundRequestDto>.Failure("The invoice or refund request changed concurrently. Reload and retry.", 409);
        }

        return BillingResult<BillingRefundRequestDto>.Success(ToDto(entity, invoice.InvoiceNumber));
    }

    private static BillingRefundRequestDto ToDto(BillingRefundRequest x, string invoiceNumber) =>
        new(x.Id, x.HospitalId, x.DepartmentId, x.InvoiceId, invoiceNumber, x.PatientId,
            x.RequestNumber, x.DocumentType, x.Amount, x.RefundMethod, x.Reason, x.Status,
            x.CreditNoteNumber, x.SettlementReference, x.RequestedBySubject, x.RequestedAtUtc,
            x.ReviewedBySubject, x.ReviewedAtUtc, x.ReviewNotes, x.SettledBySubject, x.SettledAtUtc);
}
