using HeapCare.Application.Billing;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed class BillingService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext) : IBillingService
{
    public async Task<BillingResult<BillingServiceItemDto>> CreateServiceItemAsync(
        Guid hospitalId, BillingServiceItemInput input, CancellationToken ct)
    {
        if (!roleAssignmentContext.CanManageHospital(BillingPermissions.CatalogueManage, hospitalId))
            return BillingResult<BillingServiceItemDto>.Failure("Hospital not found.", 404);
        var validation = ValidateServiceItem(input);
        if (validation is not null) return BillingResult<BillingServiceItemDto>.Failure(validation, 400);
        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.BillingServiceItems.AnyAsync(x => x.HospitalId == hospitalId && x.Code == code, ct))
            return BillingResult<BillingServiceItemDto>.Failure("A service with this code already exists at the hospital.", 409);

        var item = new BillingServiceItem
        {
            HospitalId = hospitalId, Code = code, Name = input.Name.Trim(),
            Category = input.Category.Trim(), UnitPrice = decimal.Round(input.UnitPrice, 2),
            IsActive = input.IsActive
        };
        db.BillingServiceItems.Add(item);
        await db.SaveChangesAsync(ct);
        return BillingResult<BillingServiceItemDto>.Success(ToDto(item));
    }

    public async Task<BillingResult<BillingServiceItemDto>> UpdateServiceItemAsync(
        Guid hospitalId, Guid serviceItemId, BillingServiceItemInput input, CancellationToken ct)
    {
        if (!roleAssignmentContext.CanManageHospital(BillingPermissions.CatalogueManage, hospitalId))
            return BillingResult<BillingServiceItemDto>.Failure("Service item not found.", 404);
        var validation = ValidateServiceItem(input);
        if (validation is not null) return BillingResult<BillingServiceItemDto>.Failure(validation, 400);
        var item = await db.BillingServiceItems.FirstOrDefaultAsync(
            x => x.Id == serviceItemId && x.HospitalId == hospitalId, ct);
        if (item is null) return BillingResult<BillingServiceItemDto>.Failure("Service item not found.", 404);
        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.BillingServiceItems.AnyAsync(
            x => x.HospitalId == hospitalId && x.Code == code && x.Id != serviceItemId, ct))
            return BillingResult<BillingServiceItemDto>.Failure("A service with this code already exists at the hospital.", 409);
        item.Code = code;
        item.Name = input.Name.Trim();
        item.Category = input.Category.Trim();
        item.UnitPrice = decimal.Round(input.UnitPrice, 2);
        item.IsActive = input.IsActive;
        await db.SaveChangesAsync(ct);
        return BillingResult<BillingServiceItemDto>.Success(ToDto(item));
    }

    public async Task<BillingResult<IReadOnlyList<BillingServiceItemDto>>> ListServiceItemsAsync(
        Guid hospitalId, bool includeInactive, CancellationToken ct)
    {
        if (!HasHospitalWideScope(BillingPermissions.InvoiceRead, hospitalId))
            return BillingResult<IReadOnlyList<BillingServiceItemDto>>.Failure("Hospital not found.", 404);
        var query = db.BillingServiceItems.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        if (!includeInactive) query = query.Where(x => x.IsActive);
        var items = await query.OrderBy(x => x.Category).ThenBy(x => x.Name)
            .Select(x => new BillingServiceItemDto(x.Id, x.HospitalId, x.Code, x.Name, x.Category, x.UnitPrice, x.IsActive))
            .ToListAsync(ct);
        return BillingResult<IReadOnlyList<BillingServiceItemDto>>.Success(items);
    }

    public async Task<BillingResult<InvoiceDto>> CreateInvoiceAsync(
        Guid hospitalId, InvoiceCreateInput input, CancellationToken ct)
    {
        if (input.QueueEntryId == Guid.Empty || input.Lines is null || input.Lines.Count is < 1 or > 50)
            return BillingResult<InvoiceDto>.Failure("A queue visit and between 1 and 50 invoice lines are required.", 400);
        var queue = await db.QueueEntries.FirstOrDefaultAsync(
            x => x.Id == input.QueueEntryId && x.HospitalId == hospitalId, ct);
        if (queue is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.InvoiceManage, hospitalId, queue.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Queue visit not found.", 404);
        if (queue.Status is not ("InProgress" or "Completed"))
            return BillingResult<InvoiceDto>.Failure("An invoice can only be issued for an in-progress or completed OPD visit.", 409);
        var visitLockKey = $"billing-invoice:{db.CurrentTenantId}:{queue.Id}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({visitLockKey}, 0))", ct);
        if (await db.BillingInvoices.AnyAsync(x => x.QueueEntryId == queue.Id, ct))
            return BillingResult<InvoiceDto>.Failure("An invoice has already been issued for this visit.", 409);

        if (input.Lines.Any(x => x.ServiceItemId == Guid.Empty || x.Quantity is < 1 or > 1000) ||
            input.Lines.Select(x => x.ServiceItemId).Distinct().Count() != input.Lines.Count)
            return BillingResult<InvoiceDto>.Failure("Each invoice line must reference a unique service and quantity between 1 and 1000.", 400);

        var ids = input.Lines.Select(x => x.ServiceItemId).ToArray();
        var services = await db.BillingServiceItems
            .Where(x => x.HospitalId == hospitalId && x.IsActive && ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        if (services.Count != ids.Length)
            return BillingResult<InvoiceDto>.Failure("One or more services are unavailable at this hospital.", 409);

        var invoice = new BillingInvoice
        {
            HospitalId = hospitalId, DepartmentId = queue.DepartmentId,
            QueueEntryId = queue.Id, PatientId = queue.PatientId,
            InvoiceNumber = string.Empty, IssuedAtUtc = DateTimeOffset.UtcNow,
            Status = InvoiceStatuses.Issued
        };
        invoice.InvoiceNumber = $"INV-{invoice.IssuedAtUtc:yyyyMMdd}-{invoice.Id.ToString("N")[..8].ToUpperInvariant()}";
        var lines = input.Lines.Select(line =>
        {
            var service = services[line.ServiceItemId];
            var lineTotal = decimal.Round(service.UnitPrice * line.Quantity, 2, MidpointRounding.AwayFromZero);
            return new BillingInvoiceLine
            {
                HospitalId = hospitalId, InvoiceId = invoice.Id, ServiceItemId = service.Id,
                ServiceCode = service.Code, Description = service.Name,
                Quantity = line.Quantity, UnitPrice = service.UnitPrice, LineTotal = lineTotal
            };
        }).ToArray();
        invoice.Subtotal = lines.Sum(x => x.LineTotal);
        invoice.Status = invoice.Subtotal == 0m ? InvoiceStatuses.Paid : InvoiceStatuses.Issued;
        db.BillingInvoices.Add(invoice);
        db.BillingInvoiceLines.AddRange(lines);
        await db.SaveChangesAsync(ct);
        return BillingResult<InvoiceDto>.Success(new(
            invoice.Id, invoice.HospitalId, invoice.QueueEntryId, invoice.PatientId,
            invoice.InvoiceNumber, invoice.IssuedAtUtc, invoice.Status, invoice.Subtotal,
            0m, invoice.Subtotal, lines.Select(ToDto).ToArray()));
    }

    public async Task<BillingResult<InvoiceDto>> GetInvoiceAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);
        var lines = await db.BillingInvoiceLines.AsNoTracking().Where(x => x.InvoiceId == invoice.Id)
            .OrderBy(x => x.CreatedAtUtc).Select(x => new InvoiceLineDto(
                x.Id, x.ServiceCode, x.Description, x.Quantity, x.UnitPrice, x.LineTotal)).ToListAsync(ct);
        var paid = await db.BillingPayments.Where(x => x.InvoiceId == invoice.Id).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        return BillingResult<InvoiceDto>.Success(ToInvoiceDto(invoice, lines, paid));
    }

    public async Task<BillingResult<BillingInvoicePatientIdentityDto>> GetInvoicePatientIdentityAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || invoiceId == Guid.Empty)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Invoice not found.", 404);

        var invoice = await db.BillingInvoices.AsNoTracking()
            .Where(value => value.Id == invoiceId && value.HospitalId == hospitalId)
            .Select(value => new { value.PatientId, value.DepartmentId })
            .FirstOrDefaultAsync(ct);

        if (invoice is null)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Invoice not found.", 404);

        // Both billing-purpose grants must belong to the same active assignment.
        // General patient.identity.read does not implicitly authorize billing identity.
        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead);
        var hasMatchingScope = authorizedScopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital &&
             scope.HospitalId == hospitalId) ||
            (scope.ScopeType == OrganizationScopeTypes.Department &&
             scope.HospitalId == hospitalId &&
             scope.DepartmentId == invoice.DepartmentId));

        if (!hasMatchingScope)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Invoice not found.", 404);

        // Resolve identity only from the registration for the selected Hospital.
        // The query deliberately does not select DateOfBirth or any chart fields.
        var patient = await db.HospitalPatientRegistrations.AsNoTracking()
            .Where(registration =>
                registration.HospitalId == hospitalId &&
                registration.PatientId == invoice.PatientId)
            .Select(registration => new
            {
                registration.Patient.GivenName,
                registration.Patient.MiddleName,
                registration.Patient.FamilyName
            })
            .SingleOrDefaultAsync(ct);

        if (patient is null)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Invoice not found.", 404);

        var medicalRecordNumber = await db.PatientIdentifiers.AsNoTracking()
            .Where(identifier =>
                identifier.HospitalId == hospitalId &&
                identifier.PatientId == invoice.PatientId &&
                identifier.TypeCode == PatientIdentifierTypes.MedicalRecordNumber)
            .Select(identifier => identifier.Value)
            .SingleOrDefaultAsync(ct);

        var patientName = string.Join(" ", new[]
        {
            patient.GivenName,
            patient.MiddleName,
            patient.FamilyName
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

        return BillingResult<BillingInvoicePatientIdentityDto>.Success(
            new BillingInvoicePatientIdentityDto(patientName, medicalRecordNumber));
    }

    public async Task<BillingResult<BillingPatientLedgerPage>> SearchPatientLedgerAsync(
        Guid hospitalId, BillingPatientLedgerSearchInput input, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || input is null ||
            string.IsNullOrWhiteSpace(input.SearchText) || input.SearchText.Length > 100)
            return BillingResult<BillingPatientLedgerPage>.Failure("A patient name prefix or exact Hospital MRN is required.", 400);

        var normalizedSearch = PatientNameNormalizer.Normalize(input.SearchText);
        if (normalizedSearch is null || normalizedSearch.Length < 3)
            return BillingResult<BillingPatientLedgerPage>.Failure("Enter at least three characters to search the patient ledger.", 400);

        // The selected Hospital is always an explicit filter. A Tenant-scoped
        // assignment does not turn this into a cross-Hospital search.
        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead);
        var hasHospitalWideScope = authorizedScopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId));
        var authorizedDepartmentIds = authorizedScopes
            .Where(scope =>
                scope.ScopeType == OrganizationScopeTypes.Department &&
                scope.HospitalId == hospitalId &&
                scope.DepartmentId is not null)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalWideScope && authorizedDepartmentIds.Length == 0)
            return BillingResult<BillingPatientLedgerPage>.Failure("Patient billing ledger not found.", 404);

        if (input.DepartmentId is Guid requestedDepartmentId)
        {
            if (requestedDepartmentId == Guid.Empty ||
                (!hasHospitalWideScope && !authorizedDepartmentIds.Contains(requestedDepartmentId)))
                return BillingResult<BillingPatientLedgerPage>.Failure("Patient billing ledger not found.", 404);
        }

        var page = Math.Clamp(input.Page, 1, 2_000_000);
        var pageSize = input.PageSize < 1 ? 25 : Math.Min(input.PageSize, 25);

        var query =
            from invoice in db.BillingInvoices.AsNoTracking()
            join registration in db.HospitalPatientRegistrations.AsNoTracking()
                on new { invoice.TenantId, invoice.HospitalId, invoice.PatientId }
                equals new { registration.TenantId, registration.HospitalId, registration.PatientId }
            join patient in db.Patients.AsNoTracking()
                on new { registration.TenantId, registration.PatientId }
                equals new { patient.TenantId, PatientId = patient.Id }
            where invoice.HospitalId == hospitalId
            select new { Invoice = invoice, Patient = patient };

        if (input.DepartmentId is Guid departmentId)
            query = query.Where(row => row.Invoice.DepartmentId == departmentId);
        else if (!hasHospitalWideScope)
            query = query.Where(row => authorizedDepartmentIds.Contains(row.Invoice.DepartmentId));

        // Name search is prefix-only on normalized name components. MRN is an
        // exact match against the selected Hospital's normalized local identifier.
        query = query.Where(row =>
            row.Patient.NormalizedGivenName.StartsWith(normalizedSearch) ||
            (row.Patient.NormalizedMiddleName ?? string.Empty).StartsWith(normalizedSearch) ||
            (row.Patient.NormalizedFamilyName ?? string.Empty).StartsWith(normalizedSearch) ||
            db.PatientIdentifiers.Any(identifier =>
                identifier.HospitalId == hospitalId &&
                identifier.PatientId == row.Invoice.PatientId &&
                identifier.TypeCode == PatientIdentifierTypes.MedicalRecordNumber &&
                identifier.NormalizedValue == normalizedSearch));

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(row => row.Invoice.IssuedAtUtc)
            .ThenBy(row => row.Invoice.InvoiceNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new
            {
                row.Patient.GivenName,
                row.Patient.MiddleName,
                row.Patient.FamilyName,
                row.Invoice.InvoiceNumber,
                row.Invoice.IssuedAtUtc,
                row.Invoice.Status,
                row.Invoice.Subtotal,
                MedicalRecordNumber = db.PatientIdentifiers
                    .Where(identifier =>
                        identifier.HospitalId == hospitalId &&
                        identifier.PatientId == row.Invoice.PatientId &&
                        identifier.TypeCode == PatientIdentifierTypes.MedicalRecordNumber)
                    .Select(identifier => identifier.Value)
                    .FirstOrDefault(),
                AmountPaid = db.BillingPayments
                    .Where(payment =>
                        payment.HospitalId == hospitalId &&
                        payment.InvoiceId == row.Invoice.Id)
                    .Select(payment => (decimal?)payment.Amount)
                    .Sum() ?? 0m
            })
            .ToListAsync(ct);

        var items = rows.Select(row =>
        {
            var patientName = string.Join(" ", new[]
            {
                row.GivenName,
                row.MiddleName,
                row.FamilyName
            }.Where(value => !string.IsNullOrWhiteSpace(value)));

            return new BillingPatientLedgerEntryDto(
                patientName,
                row.MedicalRecordNumber,
                row.InvoiceNumber,
                row.IssuedAtUtc,
                row.Status,
                row.Subtotal,
                row.AmountPaid,
                row.Subtotal - row.AmountPaid);
        }).ToArray();

        return BillingResult<BillingPatientLedgerPage>.Success(
            new BillingPatientLedgerPage(items, page, pageSize, totalCount));
    }

    public async Task<BillingResult<PendingInvoiceVisitPage>> ListPendingInvoiceVisitsAsync(
        Guid hospitalId, Guid departmentId, DateOnly businessDate, int page, int pageSize, CancellationToken ct)
    {
        if (departmentId == Guid.Empty || businessDate == default)
            return BillingResult<PendingInvoiceVisitPage>.Failure("A department and business date are required.", 400);

        // Verify the requested department against the same active role assignment
        // that grants invoice management; a route-level policy is not sufficient.
        if (!roleAssignmentContext.CanManageDepartment(BillingPermissions.InvoiceManage, hospitalId, departmentId))
            return BillingResult<PendingInvoiceVisitPage>.Failure("Billing visits not found.", 404);

        page = Math.Max(1, Math.Min(page, 2_000_000));
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.QueueEntries.AsNoTracking().Where(entry =>
            entry.HospitalId == hospitalId &&
            entry.DepartmentId == departmentId &&
            entry.QueueDateLocal == businessDate &&
            (entry.Status == "InProgress" || entry.Status == "Completed") &&
            !db.BillingInvoices.Any(invoice =>
                invoice.HospitalId == hospitalId && invoice.QueueEntryId == entry.Id));

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(entry => entry.CheckedInAtUtc)
            .ThenBy(entry => entry.TokenNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(entry => new PendingInvoiceVisitDto(
                entry.TokenNumber,
                entry.Status,
                entry.CheckedInAtUtc!.Value))
            .ToListAsync(ct);

        return BillingResult<PendingInvoiceVisitPage>.Success(
            new PendingInvoiceVisitPage(items, page, pageSize, totalCount));
    }

    public async Task<BillingResult<InvoiceDto>> GetInvoiceForVisitAsync(
        Guid hospitalId, Guid queueEntryId, CancellationToken ct)
    {
        if (queueEntryId == Guid.Empty)
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);

        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.QueueEntryId == queueEntryId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);

        var lines = await db.BillingInvoiceLines.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id)
            .OrderBy(x => x.CreatedAtUtc)
            .Select(x => new InvoiceLineDto(x.Id, x.ServiceCode, x.Description, x.Quantity, x.UnitPrice, x.LineTotal))
            .ToListAsync(ct);
        var paid = await db.BillingPayments.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        return BillingResult<InvoiceDto>.Success(ToInvoiceDto(invoice, lines, paid));
    }

    public async Task<BillingResult<PaymentDto>> RecordPaymentAsync(
        Guid hospitalId, Guid invoiceId, PaymentCreateInput input, CancellationToken ct)
    {
        if (input.Amount <= 0 || input.Amount > 9_999_999_999_999_999.99m || decimal.Round(input.Amount, 2) != input.Amount)
            return BillingResult<PaymentDto>.Failure("Payment amount must be positive and have at most two decimal places.", 400);
        if (!PaymentMethods.IsSupported(input.Method))
            return BillingResult<PaymentDto>.Failure("Payment method must be Cash, UPI, Card or BankTransfer.", 400);
        if (input.Reference?.Trim().Length > 80)
            return BillingResult<PaymentDto>.Failure("Payment reference must be at most 80 characters.", 400);

        var invoice = await db.BillingInvoices.FirstOrDefaultAsync(
            x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.PaymentManage, hospitalId, invoice.DepartmentId))
            return BillingResult<PaymentDto>.Failure("Invoice not found.", 404);

        var paid = await db.BillingPayments.Where(x => x.InvoiceId == invoice.Id)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var due = invoice.Subtotal - paid;
        if (input.Amount > due)
            return BillingResult<PaymentDto>.Failure("Payment exceeds the outstanding invoice balance.", 409);
        if (due <= 0)
            return BillingResult<PaymentDto>.Failure("The invoice is already fully paid.", 409);

        // PaymentSequence and the EF concurrency token serialize concurrent payments
        // against this invoice. The payment and sequence update commit atomically
        // inside the request audit transaction.
        invoice.PaymentSequence = checked(invoice.PaymentSequence + 1);
        invoice.Status = input.Amount == due ? InvoiceStatuses.Paid : InvoiceStatuses.PartiallyPaid;
        var payment = new BillingPayment
        {
            HospitalId = hospitalId, InvoiceId = invoice.Id,
            ReceiptNumber = string.Empty, Amount = input.Amount,
            Method = input.Method, Reference = string.IsNullOrWhiteSpace(input.Reference) ? null : input.Reference.Trim(),
            PaidAtUtc = DateTimeOffset.UtcNow
        };
        payment.ReceiptNumber = $"RCT-{payment.PaidAtUtc:yyyyMMdd}-{payment.Id.ToString("N")[..8].ToUpperInvariant()}";
        db.BillingPayments.Add(payment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return BillingResult<PaymentDto>.Failure("The invoice balance changed during payment. Refresh the invoice and retry.", 409);
        }
        return BillingResult<PaymentDto>.Success(ToDto(payment));
    }

    public async Task<BillingResult<IReadOnlyList<PaymentDto>>> ListPaymentsAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<IReadOnlyList<PaymentDto>>.Failure("Invoice not found.", 404);

        var payments = await db.BillingPayments.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id && x.HospitalId == hospitalId)
            .OrderBy(x => x.PaidAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => new PaymentDto(
                x.Id, x.InvoiceId, x.ReceiptNumber, x.Amount, x.Method, x.Reference, x.PaidAtUtc))
            .ToListAsync(ct);

        return BillingResult<IReadOnlyList<PaymentDto>>.Success(payments);
    }

    public async Task<BillingResult<ReceiptDto>> GetReceiptAsync(
        Guid hospitalId, Guid paymentId, CancellationToken ct)
    {
        var payment = await db.BillingPayments.AsNoTracking()
            .Join(db.BillingInvoices.AsNoTracking(), p => p.InvoiceId, i => i.Id, (p, i) => new { Payment = p, Invoice = i })
            .FirstOrDefaultAsync(x => x.Payment.Id == paymentId && x.Payment.HospitalId == hospitalId, ct);
        if (payment is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, payment.Invoice.DepartmentId))
            return BillingResult<ReceiptDto>.Failure("Receipt not found.", 404);
        return BillingResult<ReceiptDto>.Success(new(
            payment.Payment.ReceiptNumber, payment.Invoice.InvoiceNumber, hospitalId,
            payment.Invoice.PatientId, payment.Payment.Amount, payment.Payment.Method,
            payment.Payment.Reference, payment.Payment.PaidAtUtc));
    }

    public async Task<BillingResult<DailyCollectionReportDto>> GetDailyCollectionAsync(
        Guid hospitalId, DateOnly businessDate, string timeZoneId, CancellationToken ct)
    {
        if (!HasHospitalWideScope(BillingPermissions.ReportRead, hospitalId))
            return BillingResult<DailyCollectionReportDto>.Failure("Hospital not found.", 404);
        if (string.IsNullOrWhiteSpace(timeZoneId) || timeZoneId.Length > 100)
            return BillingResult<DailyCollectionReportDto>.Failure("A valid time zone is required.", 400);
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return BillingResult<DailyCollectionReportDto>.Failure("The time zone is not recognized.", 400); }
        catch (InvalidTimeZoneException) { return BillingResult<DailyCollectionReportDto>.Failure("The time zone is invalid.", 400); }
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

    private bool HasHospitalWideScope(string permissionCode, Guid hospitalId) =>
        roleAssignmentContext.GetAuthorizedScopes(permissionCode).Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId));

    private static string? ValidateServiceItem(BillingServiceItemInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || input.Code.Trim().Length > 40)
            return "Service code is required and must be at most 40 characters.";
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 160)
            return "Service name is required and must be at most 160 characters.";
        if (string.IsNullOrWhiteSpace(input.Category) || input.Category.Trim().Length > 80)
            return "Service category is required and must be at most 80 characters.";
        if (input.UnitPrice < 0 || input.UnitPrice > 99_999_999_999.99m || decimal.Round(input.UnitPrice, 2) != input.UnitPrice)
            return "Service price must be non-negative and have at most two decimal places.";
        return null;
    }

    private static BillingServiceItemDto ToDto(BillingServiceItem x) =>
        new(x.Id, x.HospitalId, x.Code, x.Name, x.Category, x.UnitPrice, x.IsActive);
    private static InvoiceLineDto ToDto(BillingInvoiceLine x) =>
        new(x.Id, x.ServiceCode, x.Description, x.Quantity, x.UnitPrice, x.LineTotal);
    private static PaymentDto ToDto(BillingPayment x) =>
        new(x.Id, x.InvoiceId, x.ReceiptNumber, x.Amount, x.Method, x.Reference, x.PaidAtUtc);
    private static InvoiceDto ToInvoiceDto(BillingInvoice invoice, IReadOnlyList<InvoiceLineDto> lines, decimal paid) =>
        new(invoice.Id, invoice.HospitalId, invoice.QueueEntryId, invoice.PatientId, invoice.InvoiceNumber,
            invoice.IssuedAtUtc, invoice.Status, invoice.Subtotal, paid, invoice.Subtotal - paid, lines);
}
