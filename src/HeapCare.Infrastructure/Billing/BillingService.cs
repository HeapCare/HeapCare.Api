using HeapCare.Application.Billing;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Patients;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Billing;

public sealed partial class BillingService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignmentContext,
    IHttpContextAccessor httpContextAccessor) : IBillingService
{
    private string? ActorIssuer =>
        httpContextAccessor.HttpContext?.User.FindFirst("heapcare:validated_issuer")?.Value ??
        httpContextAccessor.HttpContext?.User.FindFirst("iss")?.Value;

    private string? ActorSubject =>
        httpContextAccessor.HttpContext?.User.FindFirst("sub")?.Value;

    private bool HasActor() =>
        !string.IsNullOrWhiteSpace(ActorIssuer) && !string.IsNullOrWhiteSpace(ActorSubject);

    private bool SameActor(string? otherIssuer, string? otherSubject) =>
        HasActor() &&
        string.Equals(ActorIssuer, otherIssuer, StringComparison.Ordinal) &&
        string.Equals(ActorSubject, otherSubject, StringComparison.Ordinal);

    public async Task<BillingResult<BillingServiceItemDto>> CreateServiceItemAsync(
        Guid hospitalId, BillingServiceItemInput input, CancellationToken ct)
    {
        if (!roleAssignmentContext.CanManageHospital(BillingPermissions.CatalogueManage, hospitalId))
            return BillingResult<BillingServiceItemDto>.Failure("Hospital not found.", 404);
        var validation = ValidateServiceItem(input);
        if (validation is not null) return BillingResult<BillingServiceItemDto>.Failure(validation, 400);

        if (input.DepartmentId is Guid deptId)
        {
            if (deptId == Guid.Empty || !await db.Departments.AnyAsync(x => x.Id == deptId && x.HospitalId == hospitalId, ct))
                return BillingResult<BillingServiceItemDto>.Failure("Department not found at this hospital.", 404);
        }

        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.BillingServiceItems.AnyAsync(x => x.HospitalId == hospitalId && x.Code == code, ct))
            return BillingResult<BillingServiceItemDto>.Failure("A service with this code already exists at the hospital.", 409);

        var item = new BillingServiceItem
        {
            HospitalId = hospitalId,
            DepartmentId = input.DepartmentId,
            Code = code,
            Name = input.Name.Trim(),
            Category = input.Category.Trim(),
            ServiceType = string.IsNullOrWhiteSpace(input.ServiceType) ? BillingServiceTypes.General : input.ServiceType.Trim(),
            UnitPrice = decimal.Round(input.UnitPrice, 2, MidpointRounding.AwayFromZero),
            DefaultTaxRatePercent = decimal.Round(input.DefaultTaxRatePercent, 2, MidpointRounding.AwayFromZero),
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

        if (input.DepartmentId is Guid deptId)
        {
            if (deptId == Guid.Empty || !await db.Departments.AnyAsync(x => x.Id == deptId && x.HospitalId == hospitalId, ct))
                return BillingResult<BillingServiceItemDto>.Failure("Department not found at this hospital.", 404);
        }

        var item = await db.BillingServiceItems.FirstOrDefaultAsync(
            x => x.Id == serviceItemId && x.HospitalId == hospitalId, ct);
        if (item is null) return BillingResult<BillingServiceItemDto>.Failure("Service item not found.", 404);
        var code = input.Code.Trim().ToUpperInvariant();
        if (await db.BillingServiceItems.AnyAsync(
            x => x.HospitalId == hospitalId && x.Code == code && x.Id != serviceItemId, ct))
            return BillingResult<BillingServiceItemDto>.Failure("A service with this code already exists at the hospital.", 409);

        item.DepartmentId = input.DepartmentId;
        item.Code = code;
        item.Name = input.Name.Trim();
        item.Category = input.Category.Trim();
        item.ServiceType = string.IsNullOrWhiteSpace(input.ServiceType) ? BillingServiceTypes.General : input.ServiceType.Trim();
        item.UnitPrice = decimal.Round(input.UnitPrice, 2, MidpointRounding.AwayFromZero);
        item.DefaultTaxRatePercent = decimal.Round(input.DefaultTaxRatePercent, 2, MidpointRounding.AwayFromZero);
        item.IsActive = input.IsActive;
        await db.SaveChangesAsync(ct);
        return BillingResult<BillingServiceItemDto>.Success(ToDto(item));
    }

    public async Task<BillingResult<IReadOnlyList<BillingServiceItemDto>>> ListServiceItemsAsync(
        Guid hospitalId, bool includeInactive, CancellationToken ct)
    {
        if (!HasHospitalWideScope(BillingPermissions.InvoiceRead, hospitalId) &&
            !HasHospitalWideScope(BillingPermissions.ChargeManage, hospitalId))
            return BillingResult<IReadOnlyList<BillingServiceItemDto>>.Failure("Hospital not found.", 404);
        var query = db.BillingServiceItems.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        if (!includeInactive) query = query.Where(x => x.IsActive);
        var items = await query.OrderBy(x => x.Category).ThenBy(x => x.Name)
            .Select(x => new BillingServiceItemDto(
                x.Id, x.HospitalId, x.Code, x.Name, x.Category, x.UnitPrice, x.IsActive,
                x.DepartmentId, x.ServiceType, x.DefaultTaxRatePercent))
            .ToListAsync(ct);
        return BillingResult<IReadOnlyList<BillingServiceItemDto>>.Success(items);
    }

    public async Task<BillingResult<InvoiceDto>> CreateInvoiceAsync(
        Guid hospitalId, InvoiceCreateInput input, CancellationToken ct)
    {
        if (input is null || input.QueueEntryId == Guid.Empty || input.Lines is null || input.Lines.Count is < 1 or > 50)
            return BillingResult<InvoiceDto>.Failure("A queue visit and between 1 and 50 invoice lines are required.", 400);

        var tpaError = ValidateTpaFields(input.TpaHandoffStatus, input.SponsorName, input.TpaReference);
        if (tpaError is not null)
            return BillingResult<InvoiceDto>.Failure(tpaError, 400);

        var queue = await db.QueueEntries.FirstOrDefaultAsync(
            x => x.Id == input.QueueEntryId && x.HospitalId == hospitalId, ct);
        if (queue is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.InvoiceManage, hospitalId, queue.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Queue visit not found.", 404);
        if (queue.Status is not ("InProgress" or "Completed"))
            return BillingResult<InvoiceDto>.Failure("An invoice can only be issued for an in-progress or completed OPD visit.", 409);

        var visitLockKey = $"billing-invoice:{db.CurrentTenantId}:{queue.Id}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({visitLockKey}, 0))", ct);
        if (await db.BillingInvoices.AnyAsync(x => x.QueueEntryId == queue.Id && !x.IsSupplemental, ct))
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

        var lineValidation = ValidateLineAdjustments(input.Lines, services);
        if (lineValidation is not null)
            return BillingResult<InvoiceDto>.Failure(lineValidation, 400);

        var now = DateTimeOffset.UtcNow;
        var tpaStatus = NormalizeTpaStatus(input.TpaHandoffStatus);
        var invoice = new BillingInvoice
        {
            HospitalId = hospitalId,
            DepartmentId = queue.DepartmentId,
            QueueEntryId = queue.Id,
            SourceQueueEntryId = queue.Id,
            PatientId = queue.PatientId,
            BillingChannel = BillingChannels.Opd,
            IsSupplemental = false,
            InvoiceNumber = string.Empty,
            IssuedAtUtc = now,
            Status = InvoiceStatuses.Issued,
            IsNonStatutoryEstimate = true,
            SponsorName = NormalizeOptionalText(input.SponsorName, 120),
            TpaHandoffStatus = tpaStatus,
            TpaReference = NormalizeOptionalText(input.TpaReference, 80),
            TpaUpdatedAtUtc = tpaStatus != BillingTpaHandoffStatuses.NotApplicable ? now : null
        };
        invoice.InvoiceNumber = $"INV-{invoice.IssuedAtUtc:yyyyMMdd}-{invoice.Id.ToString("N")[..8].ToUpperInvariant()}";

        var lines = BuildInvoiceLines(hospitalId, invoice.Id, queue.DepartmentId, input.Lines, services);
        ApplyInvoiceTotals(invoice, lines);

        db.BillingInvoices.Add(invoice);
        db.BillingInvoiceLines.AddRange(lines);
        await db.SaveChangesAsync(ct);

        return BillingResult<InvoiceDto>.Success(ToInvoiceDto(invoice, lines.Select(ToDto).ToArray(), 0m, 0m, 0m));
    }

    public async Task<BillingResult<InvoiceDto>> CreateIpdInvoiceAsync(
        Guid hospitalId, IpdInvoiceCreateInput input, CancellationToken ct)
    {
        if (input is null || input.AdmissionId == Guid.Empty || input.DepartmentId == Guid.Empty ||
            input.Lines is null || input.Lines.Count is < 1 or > 50)
            return BillingResult<InvoiceDto>.Failure("An inpatient admission, department and 1 to 50 invoice lines are required.", 400);

        if (!roleAssignmentContext.CanManageDepartment(BillingPermissions.InvoiceManage, hospitalId, input.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Inpatient admission not found.", 404);

        var tpaError = ValidateTpaFields(input.TpaHandoffStatus, input.SponsorName, input.TpaReference);
        if (tpaError is not null)
            return BillingResult<InvoiceDto>.Failure(tpaError, 400);

        var admission = await db.InpatientAdmissions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == input.AdmissionId && x.HospitalId == hospitalId, ct);
        if (admission is null)
            return BillingResult<InvoiceDto>.Failure("Inpatient admission not found.", 404);
        if (admission.Status == InpatientAdmissionStatuses.Cancelled)
            return BillingResult<InvoiceDto>.Failure("Cannot issue an invoice for a cancelled inpatient admission.", 409);

        if (!await db.Departments.AsNoTracking().AnyAsync(x => x.Id == input.DepartmentId && x.HospitalId == hospitalId, ct))
            return BillingResult<InvoiceDto>.Failure("Department not found.", 404);

        if (input.Lines.Any(x => x.ServiceItemId == Guid.Empty || x.Quantity is < 1 or > 1000) ||
            input.Lines.Select(x => x.ServiceItemId).Distinct().Count() != input.Lines.Count)
            return BillingResult<InvoiceDto>.Failure("Each invoice line must reference a unique service and quantity between 1 and 1000.", 400);

        var ids = input.Lines.Select(x => x.ServiceItemId).ToArray();
        var services = await db.BillingServiceItems
            .Where(x => x.HospitalId == hospitalId && x.IsActive && ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        if (services.Count != ids.Length)
            return BillingResult<InvoiceDto>.Failure("One or more services are unavailable at this hospital.", 409);

        var lineValidation = ValidateLineAdjustments(input.Lines, services);
        if (lineValidation is not null)
            return BillingResult<InvoiceDto>.Failure(lineValidation, 400);

        var now = DateTimeOffset.UtcNow;
        var tpaStatus = NormalizeTpaStatus(input.TpaHandoffStatus);
        var invoice = new BillingInvoice
        {
            HospitalId = hospitalId,
            DepartmentId = input.DepartmentId,
            QueueEntryId = null,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            BillingChannel = BillingChannels.Ipd,
            IsSupplemental = false,
            InvoiceNumber = string.Empty,
            IssuedAtUtc = now,
            Status = InvoiceStatuses.Issued,
            IsNonStatutoryEstimate = true,
            SponsorName = NormalizeOptionalText(input.SponsorName, 120),
            TpaHandoffStatus = tpaStatus,
            TpaReference = NormalizeOptionalText(input.TpaReference, 80),
            TpaUpdatedAtUtc = tpaStatus != BillingTpaHandoffStatuses.NotApplicable ? now : null
        };
        invoice.InvoiceNumber = $"IPD-{invoice.IssuedAtUtc:yyyyMMdd}-{invoice.Id.ToString("N")[..8].ToUpperInvariant()}";

        var lines = BuildInvoiceLines(hospitalId, invoice.Id, input.DepartmentId, input.Lines, services);
        ApplyInvoiceTotals(invoice, lines);

        db.BillingInvoices.Add(invoice);
        db.BillingInvoiceLines.AddRange(lines);
        await db.SaveChangesAsync(ct);

        return BillingResult<InvoiceDto>.Success(ToInvoiceDto(invoice, lines.Select(ToDto).ToArray(), 0m, 0m, 0m));
    }

    public async Task<BillingResult<InvoiceDto>> GetInvoiceAsync(
        Guid hospitalId, Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.BillingInvoices.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);
        return BillingResult<InvoiceDto>.Success(await LoadInvoiceDtoAsync(invoice, ct));
    }

    public async Task<BillingResult<IReadOnlyList<InvoiceSummaryDto>>> ListAdmissionInvoicesAsync(
        Guid hospitalId, Guid admissionId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || admissionId == Guid.Empty)
            return BillingResult<IReadOnlyList<InvoiceSummaryDto>>.Failure("Inpatient admission not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.InvoiceRead);
        var hasHospitalScope = authorizedScopes.Any(s =>
            s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId));
        var authorizedDepts = authorizedScopes
            .Where(s => s.ScopeType == OrganizationScopeTypes.Department && s.HospitalId == hospitalId && s.DepartmentId.HasValue)
            .Select(s => s.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<IReadOnlyList<InvoiceSummaryDto>>.Failure("Inpatient admission not found.", 404);

        var admissionExists = await db.InpatientAdmissions.AsNoTracking()
            .AnyAsync(x => x.Id == admissionId && x.HospitalId == hospitalId, ct);
        if (!admissionExists)
            return BillingResult<IReadOnlyList<InvoiceSummaryDto>>.Failure("Inpatient admission not found.", 404);

        var query = db.BillingInvoices.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && x.AdmissionId == admissionId);
        if (!hasHospitalScope)
            query = query.Where(x => authorizedDepts.Contains(x.DepartmentId));

        var invoices = await query.OrderByDescending(x => x.IssuedAtUtc).ToListAsync(ct);
        var summaries = await BuildInvoiceSummariesAsync(hospitalId, invoices, ct);
        return BillingResult<IReadOnlyList<InvoiceSummaryDto>>.Success(summaries);
    }

    public async Task<BillingResult<InvoiceSummaryPage>> ListInvoicesAsync(
        Guid hospitalId, Guid? departmentId, string? billingChannel, string? status,
        DateOnly? fromDate, DateOnly? toDate, string? timeZoneId, int page, int pageSize, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<InvoiceSummaryPage>.Failure("Hospital not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.InvoiceRead);
        var hasHospitalScope = authorizedScopes.Any(s =>
            s.ScopeType == OrganizationScopeTypes.Tenant ||
            (s.ScopeType == OrganizationScopeTypes.Hospital && s.HospitalId == hospitalId));
        var authorizedDepts = authorizedScopes
            .Where(s => s.ScopeType == OrganizationScopeTypes.Department && s.HospitalId == hospitalId && s.DepartmentId.HasValue)
            .Select(s => s.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<InvoiceSummaryPage>.Failure("Hospital not found.", 404);

        if (departmentId is Guid reqDept)
        {
            if (reqDept == Guid.Empty || (!hasHospitalScope && !authorizedDepts.Contains(reqDept)))
                return BillingResult<InvoiceSummaryPage>.Failure("Department not found.", 404);
        }

        if (!string.IsNullOrWhiteSpace(billingChannel) && !BillingChannels.IsSupported(billingChannel.Trim()))
            return BillingResult<InvoiceSummaryPage>.Failure("Billing channel must be OPD or IPD.", 400);

        if (!string.IsNullOrWhiteSpace(status) && status.Trim() is not (
            InvoiceStatuses.Issued or InvoiceStatuses.PartiallyPaid or InvoiceStatuses.Paid
            or InvoiceStatuses.PartiallyRefunded or InvoiceStatuses.Refunded))
            return BillingResult<InvoiceSummaryPage>.Failure("Invoice status filter is invalid.", 400);

        page = Math.Clamp(page, 1, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.BillingInvoices.AsNoTracking().Where(x => x.HospitalId == hospitalId);
        if (departmentId is Guid deptFilter)
            query = query.Where(x => x.DepartmentId == deptFilter);
        else if (!hasHospitalScope)
            query = query.Where(x => authorizedDepts.Contains(x.DepartmentId));

        if (!string.IsNullOrWhiteSpace(billingChannel))
        {
            var ch = billingChannel.Trim();
            query = query.Where(x => x.BillingChannel == ch);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            query = query.Where(x => x.Status == st);
        }

        if (fromDate.HasValue || toDate.HasValue)
        {
            var tzResult = ResolveTimeZone(string.IsNullOrWhiteSpace(timeZoneId) ? "Asia/Kolkata" : timeZoneId);
            if (tzResult.Error is not null)
                return BillingResult<InvoiceSummaryPage>.Failure(tzResult.Error, 400);
            var zone = tzResult.Zone!;
            if (fromDate.HasValue)
            {
                var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(fromDate.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone), TimeSpan.Zero);
                query = query.Where(x => x.IssuedAtUtc >= startUtc);
            }
            if (toDate.HasValue)
            {
                var endUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone), TimeSpan.Zero);
                query = query.Where(x => x.IssuedAtUtc < endUtc);
            }
        }

        var total = await query.CountAsync(ct);
        var invoices = await query
            .OrderByDescending(x => x.IssuedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = await BuildInvoiceSummariesAsync(hospitalId, invoices, ct);
        return BillingResult<InvoiceSummaryPage>.Success(new InvoiceSummaryPage(items, page, pageSize, total));
    }

    public async Task<BillingResult<InvoiceDto>> UpdateInvoiceTpaHandoffAsync(
        Guid hospitalId, Guid invoiceId, InvoiceTpaHandoffUpdateInput input, CancellationToken ct)
    {
        if (input is null)
            return BillingResult<InvoiceDto>.Failure("TPA handoff details are required.", 400);

        var validation = ValidateTpaFields(input.TpaHandoffStatus, input.SponsorName, input.TpaReference);
        if (validation is not null)
            return BillingResult<InvoiceDto>.Failure(validation, 400);
        if (string.IsNullOrWhiteSpace(input.TpaHandoffStatus))
            return BillingResult<InvoiceDto>.Failure("TPA handoff status is required.", 400);

        var invoice = await db.BillingInvoices.FirstOrDefaultAsync(
            x => x.Id == invoiceId && x.HospitalId == hospitalId, ct);
        if (invoice is null || !roleAssignmentContext.CanManageDepartment(BillingPermissions.InvoiceManage, hospitalId, invoice.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);

        invoice.TpaHandoffStatus = input.TpaHandoffStatus.Trim();
        invoice.SponsorName = NormalizeOptionalText(input.SponsorName, 120);
        invoice.TpaReference = NormalizeOptionalText(input.TpaReference, 80);
        invoice.TpaUpdatedAtUtc = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return BillingResult<InvoiceDto>.Success(await LoadInvoiceDtoAsync(invoice, ct));
    }

    public async Task<BillingResult<InvoiceSummaryPage>> ListTpaHandoffSummaryAsync(
        Guid hospitalId, Guid? departmentId, string? tpaStatus, int page, int pageSize, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty)
            return BillingResult<InvoiceSummaryPage>.Failure("Hospital not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(BillingPermissions.InvoiceRead)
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
            return BillingResult<InvoiceSummaryPage>.Failure("Hospital not found.", 404);

        if (departmentId is Guid reqDept &&
            (reqDept == Guid.Empty || (!hasHospitalScope && !authorizedDepts.Contains(reqDept))))
            return BillingResult<InvoiceSummaryPage>.Failure("Department not found.", 404);

        if (!string.IsNullOrWhiteSpace(tpaStatus) && !BillingTpaHandoffStatuses.IsSupported(tpaStatus.Trim()))
            return BillingResult<InvoiceSummaryPage>.Failure("TPA handoff status filter is invalid.", 400);

        page = Math.Clamp(page, 1, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.BillingInvoices.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId);

        if (departmentId is Guid dept)
            query = query.Where(x => x.DepartmentId == dept);
        else if (!hasHospitalScope)
            query = query.Where(x => authorizedDepts.Contains(x.DepartmentId));

        if (!string.IsNullOrWhiteSpace(tpaStatus))
        {
            var st = tpaStatus.Trim();
            query = query.Where(x => x.TpaHandoffStatus == st);
        }
        else
        {
            query = query.Where(x => x.TpaHandoffStatus != BillingTpaHandoffStatuses.NotApplicable);
        }

        var total = await query.CountAsync(ct);
        var invoices = await query.OrderByDescending(x => x.IssuedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = await BuildInvoiceSummariesAsync(hospitalId, invoices, ct);
        return BillingResult<InvoiceSummaryPage>.Success(new InvoiceSummaryPage(items, page, pageSize, total));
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

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead);
        var hasMatchingScope = authorizedScopes.Any(scope =>
            (scope.ScopeType == OrganizationScopeTypes.Hospital &&
             scope.HospitalId == hospitalId) ||
            (scope.ScopeType == OrganizationScopeTypes.Department &&
             scope.HospitalId == hospitalId &&
             scope.DepartmentId == invoice.DepartmentId));

        if (!hasMatchingScope)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Invoice not found.", 404);

        return await LoadMinimumPatientIdentityAsync(hospitalId, invoice.PatientId, "Invoice not found.", ct);
    }

    public async Task<BillingResult<BillingInvoicePatientIdentityDto>> GetPatientBillingIdentityAsync(
        Guid hospitalId, Guid patientId, CancellationToken ct)
    {
        if (hospitalId == Guid.Empty || patientId == Guid.Empty)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Patient not found.", 404);

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead);
        var hasHospitalScope = authorizedScopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId);
        var authorizedDepts = authorizedScopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department &&
                            scope.HospitalId == hospitalId &&
                            scope.DepartmentId.HasValue)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

        if (!hasHospitalScope && authorizedDepts.Length == 0)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Patient not found.", 404);

        if (!hasHospitalScope)
        {
            var visibleInDepartment =
                await db.BillingInvoices.AsNoTracking().AnyAsync(x =>
                    x.HospitalId == hospitalId && x.PatientId == patientId && authorizedDepts.Contains(x.DepartmentId), ct) ||
                await db.PatientBillingCharges.AsNoTracking().AnyAsync(x =>
                    x.HospitalId == hospitalId && x.PatientId == patientId && authorizedDepts.Contains(x.DepartmentId), ct) ||
                await db.QueueEntries.AsNoTracking().AnyAsync(x =>
                    x.HospitalId == hospitalId && x.PatientId == patientId && authorizedDepts.Contains(x.DepartmentId), ct);

            if (!visibleInDepartment)
                return BillingResult<BillingInvoicePatientIdentityDto>.Failure("Patient not found.", 404);
        }

        return await LoadMinimumPatientIdentityAsync(hospitalId, patientId, "Patient not found.", ct);
    }

    private async Task<BillingResult<BillingInvoicePatientIdentityDto>> LoadMinimumPatientIdentityAsync(
        Guid hospitalId, Guid patientId, string notFoundMessage, CancellationToken ct)
    {
        // Resolve identity only from the registration for the selected Hospital.
        // The query deliberately does not select DateOfBirth or any chart fields.
        var patient = await db.HospitalPatientRegistrations.AsNoTracking()
            .Where(registration =>
                registration.HospitalId == hospitalId &&
                registration.PatientId == patientId)
            .Select(registration => new
            {
                registration.Patient.GivenName,
                registration.Patient.MiddleName,
                registration.Patient.FamilyName
            })
            .SingleOrDefaultAsync(ct);

        if (patient is null)
            return BillingResult<BillingInvoicePatientIdentityDto>.Failure(notFoundMessage, 404);

        var medicalRecordNumber = await db.PatientIdentifiers.AsNoTracking()
            .Where(identifier =>
                identifier.HospitalId == hospitalId &&
                identifier.PatientId == patientId &&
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

        var authorizedScopes = roleAssignmentContext.GetAuthorizedScopes(
            BillingPermissions.InvoiceRead,
            BillingPermissions.PatientIdentityRead);
        var hasHospitalWideScope = authorizedScopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId);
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
                row.Invoice.NetTotal,
                MedicalRecordNumber = db.PatientIdentifiers
                    .Where(identifier =>
                        identifier.HospitalId == hospitalId &&
                        identifier.PatientId == row.Invoice.PatientId &&
                        identifier.TypeCode == PatientIdentifierTypes.MedicalRecordNumber)
                    .Select(identifier => identifier.Value)
                    .FirstOrDefault(),
                GrossPaid = db.BillingPayments
                    .Where(payment =>
                        payment.HospitalId == hospitalId &&
                        payment.InvoiceId == row.Invoice.Id)
                    .Select(payment => (decimal?)payment.Amount)
                    .Sum() ?? 0m,
                Refunded = db.BillingRefundRequests
                    .Where(refund =>
                        refund.HospitalId == hospitalId &&
                        refund.InvoiceId == row.Invoice.Id &&
                        refund.DocumentType == RefundDocumentTypes.Refund &&
                        refund.Status == RefundRequestStatuses.Settled)
                    .Select(refund => (decimal?)refund.Amount)
                    .Sum() ?? 0m,
                Credited = db.BillingRefundRequests
                    .Where(refund =>
                        refund.HospitalId == hospitalId &&
                        refund.InvoiceId == row.Invoice.Id &&
                        refund.DocumentType == RefundDocumentTypes.CreditNote &&
                        refund.Status == RefundRequestStatuses.Settled)
                    .Select(refund => (decimal?)refund.Amount)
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

            var netPaid = row.GrossPaid - row.Refunded;
            var balanceDue = BillingCalculations.ComputeBalanceDue(row.NetTotal, row.GrossPaid, row.Refunded, row.Credited);

            return new BillingPatientLedgerEntryDto(
                patientName,
                row.MedicalRecordNumber,
                row.InvoiceNumber,
                row.IssuedAtUtc,
                row.Status,
                row.Subtotal,
                netPaid,
                balanceDue);
        }).ToArray();

        return BillingResult<BillingPatientLedgerPage>.Success(
            new BillingPatientLedgerPage(items, page, pageSize, totalCount));
    }

    public async Task<BillingResult<PendingInvoiceVisitPage>> ListPendingInvoiceVisitsAsync(
        Guid hospitalId, Guid departmentId, DateOnly businessDate, int page, int pageSize, CancellationToken ct)
    {
        if (departmentId == Guid.Empty || businessDate == default)
            return BillingResult<PendingInvoiceVisitPage>.Failure("A department and business date are required.", 400);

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
                invoice.HospitalId == hospitalId && invoice.QueueEntryId == entry.Id && !invoice.IsSupplemental));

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
            .FirstOrDefaultAsync(x => x.QueueEntryId == queueEntryId && x.HospitalId == hospitalId && !x.IsSupplemental, ct);
        if (invoice is null || !roleAssignmentContext.CanAccessDepartment(BillingPermissions.InvoiceRead, hospitalId, invoice.DepartmentId))
            return BillingResult<InvoiceDto>.Failure("Invoice not found.", 404);

        return BillingResult<InvoiceDto>.Success(await LoadInvoiceDtoAsync(invoice, ct));
    }

    private async Task<InvoiceDto> LoadInvoiceDtoAsync(BillingInvoice invoice, CancellationToken ct)
    {
        var lines = await db.BillingInvoiceLines.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id)
            .OrderBy(x => x.CreatedAtUtc)
            .Select(x => new InvoiceLineDto(
                x.Id, x.ServiceCode, x.Description, x.Quantity, x.UnitPrice, x.LineTotal,
                x.DepartmentId, x.DiscountAmount, x.ProvisionalTaxRatePercent, x.ProvisionalTaxAmount,
                x.NetLineTotal, x.SourceChargeId))
            .ToListAsync(ct);
        var grossPaid = await db.BillingPayments.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var refunded = await db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id && x.DocumentType == RefundDocumentTypes.Refund && x.Status == RefundRequestStatuses.Settled)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var credited = await db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.InvoiceId == invoice.Id && x.DocumentType == RefundDocumentTypes.CreditNote && x.Status == RefundRequestStatuses.Settled)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;

        return ToInvoiceDto(invoice, lines, grossPaid, refunded, credited);
    }

    private async Task<IReadOnlyList<InvoiceSummaryDto>> BuildInvoiceSummariesAsync(
        Guid hospitalId, IReadOnlyList<BillingInvoice> invoices, CancellationToken ct)
    {
        if (invoices.Count == 0)
            return Array.Empty<InvoiceSummaryDto>();

        var ids = invoices.Select(x => x.Id).ToArray();
        var paidByInvoice = await db.BillingPayments.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && ids.Contains(x.InvoiceId))
            .GroupBy(x => x.InvoiceId)
            .Select(g => new { InvoiceId = g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.InvoiceId, x => x.Total, ct);

        var refundsByInvoice = await db.BillingRefundRequests.AsNoTracking()
            .Where(x => x.HospitalId == hospitalId && ids.Contains(x.InvoiceId) && x.Status == RefundRequestStatuses.Settled)
            .GroupBy(x => new { x.InvoiceId, x.DocumentType })
            .Select(g => new { g.Key.InvoiceId, g.Key.DocumentType, Total = g.Sum(r => r.Amount) })
            .ToListAsync(ct);

        return invoices.Select(inv =>
        {
            var grossPaid = paidByInvoice.GetValueOrDefault(inv.Id, 0m);
            var refunded = refundsByInvoice
                .FirstOrDefault(r => r.InvoiceId == inv.Id && r.DocumentType == RefundDocumentTypes.Refund)?.Total ?? 0m;
            var credited = refundsByInvoice
                .FirstOrDefault(r => r.InvoiceId == inv.Id && r.DocumentType == RefundDocumentTypes.CreditNote)?.Total ?? 0m;
            var netPaid = grossPaid - refunded;
            var balance = BillingCalculations.ComputeBalanceDue(inv.NetTotal, grossPaid, refunded, credited);

            return new InvoiceSummaryDto(
                inv.Id, inv.HospitalId, inv.DepartmentId, inv.PatientId, inv.QueueEntryId, inv.AdmissionId,
                inv.BillingChannel, inv.IsSupplemental, inv.InvoiceNumber, inv.IssuedAtUtc, inv.Status,
                inv.Subtotal, inv.DiscountTotal, inv.ProvisionalTaxTotal, inv.NetTotal, netPaid,
                refunded, credited, balance, inv.SponsorName, inv.TpaHandoffStatus, inv.TpaReference);
        }).ToArray();
    }

    private bool HasHospitalWideScope(string permissionCode, Guid hospitalId) =>
        roleAssignmentContext.GetAuthorizedScopes(permissionCode).Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital && scope.HospitalId == hospitalId));

    private static string? ValidateServiceItem(BillingServiceItemInput input)
    {
        if (input is null)
            return "Service item payload is required.";
        if (string.IsNullOrWhiteSpace(input.Code) || input.Code.Trim().Length > 40)
            return "Service code is required and must be at most 40 characters.";
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 160)
            return "Service name is required and must be at most 160 characters.";
        if (string.IsNullOrWhiteSpace(input.Category) || input.Category.Trim().Length > 80)
            return "Service category is required and must be at most 80 characters.";
        if (!string.IsNullOrWhiteSpace(input.ServiceType) && !BillingServiceTypes.IsSupported(input.ServiceType.Trim()))
            return "Service type is invalid.";
        if (!BillingCalculations.HasValidCurrencyScale(input.UnitPrice) || input.UnitPrice > 99_999_999_999.99m)
            return "Service price must be non-negative and have at most two decimal places.";
        if (input.DefaultTaxRatePercent < 0m || input.DefaultTaxRatePercent > 100m ||
            decimal.Round(input.DefaultTaxRatePercent, 2) != input.DefaultTaxRatePercent)
            return "Default provisional tax rate must be between 0 and 100 with at most two decimal places.";
        return null;
    }

    private static string? ValidateLineAdjustments(
        IReadOnlyList<InvoiceLineInput> lines,
        IReadOnlyDictionary<Guid, BillingServiceItem> services)
    {
        foreach (var line in lines)
        {
            if (line.DiscountAmount < 0m || decimal.Round(line.DiscountAmount, 2) != line.DiscountAmount)
                return "Line discount amount must be non-negative and have at most two decimal places.";
            var service = services[line.ServiceItemId];
            var gross = decimal.Round(service.UnitPrice * line.Quantity, 2, MidpointRounding.AwayFromZero);
            if (line.DiscountAmount > gross)
                return "Line discount cannot exceed line gross amount.";
            var taxRate = line.EstimatedTaxRatePercent ?? service.DefaultTaxRatePercent;
            if (taxRate < 0m || taxRate > 100m || decimal.Round(taxRate, 2) != taxRate)
                return "Provisional tax rate must be between 0 and 100 with at most two decimal places.";
        }
        return null;
    }

    private static BillingInvoiceLine[] BuildInvoiceLines(
        Guid hospitalId,
        Guid invoiceId,
        Guid defaultDepartmentId,
        IReadOnlyList<InvoiceLineInput> lineInputs,
        IReadOnlyDictionary<Guid, BillingServiceItem> services) =>
        lineInputs.Select(line =>
        {
            var service = services[line.ServiceItemId];
            var rate = line.EstimatedTaxRatePercent ?? service.DefaultTaxRatePercent;
            var calc = BillingCalculations.CalculateLine(service.UnitPrice, line.Quantity, line.DiscountAmount, rate);
            return new BillingInvoiceLine
            {
                HospitalId = hospitalId,
                InvoiceId = invoiceId,
                DepartmentId = service.DepartmentId ?? defaultDepartmentId,
                ServiceItemId = service.Id,
                ServiceCode = service.Code,
                Description = service.Name,
                Quantity = line.Quantity,
                UnitPrice = service.UnitPrice,
                LineTotal = calc.GrossAmount,
                DiscountAmount = calc.DiscountAmount,
                ProvisionalTaxRatePercent = calc.ProvisionalTaxRatePercent,
                ProvisionalTaxAmount = calc.ProvisionalTaxAmount,
                NetLineTotal = calc.NetAmount
            };
        }).ToArray();

    private static void ApplyInvoiceTotals(BillingInvoice invoice, IReadOnlyCollection<BillingInvoiceLine> lines)
    {
        invoice.Subtotal = lines.Sum(x => x.LineTotal);
        invoice.DiscountTotal = lines.Sum(x => x.DiscountAmount);
        invoice.ProvisionalTaxTotal = lines.Sum(x => x.ProvisionalTaxAmount);
        invoice.NetTotal = lines.Sum(x => x.NetLineTotal);
        invoice.Status = invoice.NetTotal == 0m ? InvoiceStatuses.Paid : InvoiceStatuses.Issued;
    }

    private static string? ValidateTpaFields(string? status, string? sponsorName, string? reference)
    {
        if (!string.IsNullOrWhiteSpace(status) && !BillingTpaHandoffStatuses.IsSupported(status.Trim()))
            return "TPA handoff status must be NotApplicable, PendingPreAuth, ReadyForTpa or HandedOff.";
        if (sponsorName?.Trim().Length > 120)
            return "Sponsor name must be at most 120 characters.";
        if (reference?.Trim().Length > 80)
            return "TPA reference must be at most 80 characters.";
        return null;
    }

    private static string NormalizeTpaStatus(string? status) =>
        string.IsNullOrWhiteSpace(status) ? BillingTpaHandoffStatuses.NotApplicable : status.Trim();

    private static string? NormalizeOptionalText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static (TimeZoneInfo? Zone, string? Error) ResolveTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId) || timeZoneId.Length > 100)
            return (null, "A valid time zone is required.");
        try { return (TimeZoneInfo.FindSystemTimeZoneById(timeZoneId), null); }
        catch (TimeZoneNotFoundException) { return (null, "The time zone is not recognized."); }
        catch (InvalidTimeZoneException) { return (null, "The time zone is invalid."); }
    }

    private static string ComputeInvoiceSettlementStatus(
        decimal netTotal, decimal grossPaid, decimal settledRefunds, decimal settledCredits)
    {
        var netPaid = grossPaid - settledRefunds;
        var balanceDue = BillingCalculations.ComputeBalanceDue(netTotal, grossPaid, settledRefunds, settledCredits);

        if (settledRefunds > 0m)
        {
            if (netPaid <= 0m && settledRefunds >= grossPaid)
                return InvoiceStatuses.Refunded;
            if (balanceDue == 0m && netTotal > 0m && settledCredits == 0m)
                return InvoiceStatuses.Paid;
            return InvoiceStatuses.PartiallyRefunded;
        }

        if (balanceDue == 0m)
            return InvoiceStatuses.Paid;
        if (netPaid > 0m || settledCredits > 0m)
            return InvoiceStatuses.PartiallyPaid;
        return InvoiceStatuses.Issued;
    }

    private static BillingServiceItemDto ToDto(BillingServiceItem x) =>
        new(x.Id, x.HospitalId, x.Code, x.Name, x.Category, x.UnitPrice, x.IsActive,
            x.DepartmentId, x.ServiceType, x.DefaultTaxRatePercent);

    private static InvoiceLineDto ToDto(BillingInvoiceLine x) =>
        new(x.Id, x.ServiceCode, x.Description, x.Quantity, x.UnitPrice, x.LineTotal,
            x.DepartmentId, x.DiscountAmount, x.ProvisionalTaxRatePercent, x.ProvisionalTaxAmount,
            x.NetLineTotal, x.SourceChargeId);

    private static PaymentDto ToDto(BillingPayment x) =>
        new(x.Id, x.InvoiceId, x.ReceiptNumber, x.Amount, x.Method, x.Reference, x.PaidAtUtc);

    private static InvoiceDto ToInvoiceDto(
        BillingInvoice invoice,
        IReadOnlyList<InvoiceLineDto> lines,
        decimal grossPaid,
        decimal refunded,
        decimal credited)
    {
        var netPaid = grossPaid - refunded;
        var balanceDue = BillingCalculations.ComputeBalanceDue(invoice.NetTotal, grossPaid, refunded, credited);
        return new(
            invoice.Id,
            invoice.HospitalId,
            invoice.QueueEntryId,
            invoice.PatientId,
            invoice.InvoiceNumber,
            invoice.IssuedAtUtc,
            invoice.Status,
            invoice.Subtotal,
            netPaid,
            balanceDue,
            lines,
            invoice.DepartmentId,
            invoice.AdmissionId,
            invoice.SourceQueueEntryId,
            invoice.BillingChannel,
            invoice.IsSupplemental,
            invoice.DiscountTotal,
            invoice.ProvisionalTaxTotal,
            invoice.NetTotal,
            refunded,
            credited,
            invoice.IsNonStatutoryEstimate,
            BillingDocumentNotices.NonStatutoryInvoice,
            invoice.SponsorName,
            invoice.TpaHandoffStatus,
            invoice.TpaReference);
    }
}
