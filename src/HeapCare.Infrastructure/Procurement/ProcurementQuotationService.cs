using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Procurement;

public sealed class ProcurementQuotationService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IProcurementQuotationService
{
    private const int MaximumLines = 50;

    public async Task<ProcurementResult<ProcurementQuotationDto>> CreateAsync(
        Guid hospitalId,
        ProcurementQuotationCreateInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementQuotationDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementQuotationDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || input is null ||
            !roleAssignments.CanManageHospital(ProcurementQuotationPermissions.Manage, hospitalId))
            return Failure<ProcurementQuotationDto>("Procurement quotation target not found.", 404);

        if (input.RequisitionId == Guid.Empty || input.VendorId == Guid.Empty ||
            input.DeliveryLeadDays is < 0 or > 3650 ||
            input.ValidUntilDate == default ||
            input.Lines is null || input.Lines.Count is < 1 or > MaximumLines)
            return Failure<ProcurementQuotationDto>(
                "A requisition, vendor, valid-until date, delivery lead days (0–3650) and 1 to 50 lines are required.", 400);

        if (!string.IsNullOrWhiteSpace(input.VendorQuoteReference) &&
            ProcurementDomainSupport.Normalize(input.VendorQuoteReference, 80) is null)
            return Failure<ProcurementQuotationDto>("Vendor quote reference must be at most 80 characters.", 400);
        if (!string.IsNullOrWhiteSpace(input.Notes) &&
            ProcurementDomainSupport.Normalize(input.Notes, 1000) is null)
            return Failure<ProcurementQuotationDto>("Notes must be at most 1000 characters.", 400);

        var requisition = await db.ProcurementRequisitions.AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.Id == input.RequisitionId && x.HospitalId == hospitalId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementQuotationDto>("Procurement requisition not found.", 404);
        if (requisition.Status is ProcurementRequisitionStatuses.Cancelled or ProcurementRequisitionStatuses.Rejected)
            return Failure<ProcurementQuotationDto>(
                "Quotations cannot be recorded for a cancelled or rejected requisition.", 409);

        var vendor = await db.HospitalVendors.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == input.VendorId && x.HospitalId == hospitalId, cancellationToken);
        if (vendor is null)
            return Failure<ProcurementQuotationDto>("Hospital vendor not found.", 404);
        if (!vendor.IsActive)
            return Failure<ProcurementQuotationDto>("Quotations can only be recorded for active hospital vendors.", 409);

        var requisitionLineIds = requisition.Lines.Select(x => x.Id).ToHashSet();
        var lines = new List<ProcurementQuotationLine>(input.Lines.Count);
        for (var index = 0; index < input.Lines.Count; index++)
        {
            var line = input.Lines[index];
            var description = ProcurementDomainSupport.Normalize(line.Description, 300);
            var unit = ProcurementDomainSupport.Normalize(line.Unit, 40);
            if (!string.IsNullOrWhiteSpace(line.ItemCode) &&
                ProcurementDomainSupport.NormalizeUpperCode(line.ItemCode, 64) is null)
                return Failure<ProcurementQuotationDto>("Line item code must be at most 64 characters.", 400);
            if (line.RequisitionLineId.HasValue && !requisitionLineIds.Contains(line.RequisitionLineId.Value))
                return Failure<ProcurementQuotationDto>("Referenced requisition line does not belong to the requisition.", 400);

            if (description is null || unit is null ||
                line.Quantity <= 0 || line.Quantity > 1_000_000 ||
                line.UnitRate <= 0 || line.UnitRate > 100_000_000 ||
                line.TaxPercent < 0 || line.TaxPercent > 100)
                return Failure<ProcurementQuotationDto>(
                    "Each quotation line requires a valid description, unit, positive quantity, positive unit rate and tax percentage between 0 and 100.", 400);

            var qty = decimal.Round(line.Quantity, 3);
            var unitRate = decimal.Round(line.UnitRate, 2);
            var taxPct = decimal.Round(line.TaxPercent, 2);
            var pricing = ProcurementDomainSupport.ComputeLinePricing(qty, unitRate, taxPct);

            lines.Add(new ProcurementQuotationLine
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                RequisitionLineId = line.RequisitionLineId,
                ItemCode = ProcurementDomainSupport.NormalizeUpperCode(line.ItemCode, 64),
                Description = description,
                Quantity = qty,
                Unit = unit,
                UnitRate = unitRate,
                TaxPercent = taxPct,
                LineSubtotal = pricing.Subtotal,
                LineTaxAmount = pricing.TaxAmount,
                LineTotal = pricing.Total,
                SortOrder = index
            });
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var quotation = new ProcurementQuotation
        {
            Id = id,
            TenantId = tenantId,
            HospitalId = hospitalId,
            RequisitionId = requisition.Id,
            VendorId = vendor.Id,
            QuotationNumber = $"QT-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}",
            VendorQuoteReference = ProcurementDomainSupport.NormalizeOptional(input.VendorQuoteReference, 80),
            ValidUntilDate = input.ValidUntilDate,
            DeliveryLeadDays = input.DeliveryLeadDays,
            CurrencyCode = "INR",
            SubtotalAmount = lines.Sum(x => x.LineSubtotal),
            TaxAmount = lines.Sum(x => x.LineTaxAmount),
            TotalAmount = lines.Sum(x => x.LineTotal),
            IsSelected = false,
            Notes = ProcurementDomainSupport.NormalizeOptional(input.Notes, 1000),
            RecordedByIssuer = actor.Issuer.Trim(),
            RecordedBySubject = actor.Subject.Trim(),
            Lines = lines
        };

        db.ProcurementQuotations.Add(quotation);
        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Quotation,
            quotation.Id,
            "Recorded",
            null,
            "Recorded",
            quotation.VendorQuoteReference,
            actor,
            now);

        await db.SaveChangesAsync(cancellationToken);

        return ProcurementResult<ProcurementQuotationDto>.Created(ToDto(
            quotation,
            requisition.RequisitionNumber,
            vendor.Code,
            vendor.Name));
    }

    public async Task<ProcurementResult<ProcurementPage<ProcurementQuotationDto>>> ListAsync(
        Guid hospitalId,
        Guid? requisitionId,
        Guid? vendorId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementQuotationPermissions.Read, hospitalId))
            return Failure<ProcurementPage<ProcurementQuotationDto>>("Procurement quotations not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);

        var query = db.ProcurementQuotations.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Requisition)
            .Include(x => x.Vendor)
            .Where(x => x.HospitalId == hospitalId);

        if (requisitionId.HasValue)
            query = query.Where(x => x.RequisitionId == requisitionId.Value);
        if (vendorId.HasValue)
            query = query.Where(x => x.VendorId == vendorId.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.IsSelected)
            .ThenBy(x => x.TotalAmount)
            .ThenBy(x => x.DeliveryLeadDays)
            .ThenByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return ProcurementResult<ProcurementPage<ProcurementQuotationDto>>.Success(
            new(items.Select(x => ToDto(x, x.Requisition.RequisitionNumber, x.Vendor.Code, x.Vendor.Name)).ToArray(),
                page, pageSize, total));
    }

    public async Task<ProcurementResult<ProcurementQuotationDto>> GetAsync(
        Guid hospitalId,
        Guid quotationId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || quotationId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementQuotationPermissions.Read, hospitalId))
            return Failure<ProcurementQuotationDto>("Procurement quotation not found.", 404);

        var item = await db.ProcurementQuotations.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Requisition)
            .Include(x => x.Vendor)
            .SingleOrDefaultAsync(x => x.Id == quotationId && x.HospitalId == hospitalId, cancellationToken);

        return item is null
            ? Failure<ProcurementQuotationDto>("Procurement quotation not found.", 404)
            : ProcurementResult<ProcurementQuotationDto>.Success(
                ToDto(item, item.Requisition.RequisitionNumber, item.Vendor.Code, item.Vendor.Name));
    }

    public async Task<ProcurementResult<ProcurementQuotationComparisonDto>> CompareForRequisitionAsync(
        Guid hospitalId,
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementQuotationPermissions.Read, hospitalId))
            return Failure<ProcurementQuotationComparisonDto>("Procurement requisition not found.", 404);

        var requisition = await db.ProcurementRequisitions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == requisitionId && x.HospitalId == hospitalId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementQuotationComparisonDto>("Procurement requisition not found.", 404);

        var quotations = await db.ProcurementQuotations.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Vendor)
            .Where(x => x.HospitalId == hospitalId && x.RequisitionId == requisitionId)
            .OrderByDescending(x => x.IsSelected)
            .ThenBy(x => x.TotalAmount)
            .ThenBy(x => x.DeliveryLeadDays)
            .ThenBy(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var dtos = quotations
            .Select(x => ToDto(x, requisition.RequisitionNumber, x.Vendor.Code, x.Vendor.Name))
            .ToArray();

        var selectedId = dtos.FirstOrDefault(x => x.IsSelected)?.Id;
        var lowestTotalId = dtos.OrderBy(x => x.TotalAmount).ThenBy(x => x.DeliveryLeadDays).FirstOrDefault()?.Id;
        var fastestId = dtos.OrderBy(x => x.DeliveryLeadDays).ThenBy(x => x.TotalAmount).FirstOrDefault()?.Id;

        return ProcurementResult<ProcurementQuotationComparisonDto>.Success(new ProcurementQuotationComparisonDto(
            hospitalId,
            requisition.Id,
            requisition.RequisitionNumber,
            requisition.Title,
            requisition.Status,
            selectedId,
            lowestTotalId,
            fastestId,
            dtos));
    }

    public async Task<ProcurementResult<ProcurementQuotationDto>> SelectWinnerAsync(
        Guid hospitalId,
        Guid quotationId,
        ProcurementQuotationSelectInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementQuotationDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementQuotationDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || quotationId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementQuotationPermissions.Manage, hospitalId))
            return Failure<ProcurementQuotationDto>("Procurement quotation not found.", 404);

        var justification = ProcurementDomainSupport.Normalize(input?.Justification, 500);
        if (justification is null)
            return Failure<ProcurementQuotationDto>(
                "A selection justification of one to 500 characters is required.", 400);

        var targetMeta = await db.ProcurementQuotations.AsNoTracking()
            .Where(x => x.Id == quotationId && x.HospitalId == hospitalId)
            .Select(x => new { x.Id, x.RequisitionId })
            .SingleOrDefaultAsync(cancellationToken);
        if (targetMeta is null)
            return Failure<ProcurementQuotationDto>("Procurement quotation not found.", 404);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(
            db,
            $"quotation-select:{tenantId}:{targetMeta.RequisitionId}",
            cancellationToken);

        var quotations = await db.ProcurementQuotations
            .Include(x => x.Lines)
            .Include(x => x.Requisition)
            .Include(x => x.Vendor)
            .Where(x => x.HospitalId == hospitalId && x.RequisitionId == targetMeta.RequisitionId)
            .ToListAsync(cancellationToken);

        var winner = quotations.SingleOrDefault(x => x.Id == quotationId);
        if (winner is null)
            return Failure<ProcurementQuotationDto>("Procurement quotation not found.", 404);

        if (winner.Requisition.Status is ProcurementRequisitionStatuses.Cancelled or ProcurementRequisitionStatuses.Rejected)
            return Failure<ProcurementQuotationDto>(
                "Cannot select a quotation for a cancelled or rejected requisition.", 409);

        var now = DateTimeOffset.UtcNow;
        var priorWinners = quotations.Where(x => x.IsSelected && x.Id != quotationId).ToArray();
        if (priorWinners.Length > 0)
        {
            foreach (var prior in priorWinners)
            {
                prior.IsSelected = false;
                prior.SelectionJustification = null;
                prior.SelectedByIssuer = null;
                prior.SelectedBySubject = null;
                prior.SelectedAtUtc = null;
            }
            // Clear the previous winner before marking the new one so the partial unique
            // index on (TenantId, HospitalId, RequisitionId) WHERE IsSelected = TRUE never collides.
            await db.SaveChangesAsync(cancellationToken);
        }

        var previousStatus = winner.IsSelected ? "Selected" : "Recorded";
        winner.IsSelected = true;
        winner.SelectionJustification = justification;
        winner.SelectedByIssuer = actor.Issuer.Trim();
        winner.SelectedBySubject = actor.Subject.Trim();
        winner.SelectedAtUtc = now;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Quotation,
            winner.Id,
            "WinnerSelected",
            previousStatus,
            "Selected",
            justification,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementQuotationDto>("The quotation changed concurrently. Reload and retry.", 409); }

        return ProcurementResult<ProcurementQuotationDto>.Success(
            ToDto(winner, winner.Requisition.RequisitionNumber, winner.Vendor.Code, winner.Vendor.Name));
    }

    private static ProcurementQuotationDto ToDto(
        ProcurementQuotation value,
        string requisitionNumber,
        string vendorCode,
        string vendorName) => new(
        value.Id,
        value.HospitalId,
        value.RequisitionId,
        requisitionNumber,
        value.VendorId,
        vendorCode,
        vendorName,
        value.QuotationNumber,
        value.VendorQuoteReference,
        value.ValidUntilDate,
        value.DeliveryLeadDays,
        value.CurrencyCode,
        value.SubtotalAmount,
        value.TaxAmount,
        value.TotalAmount,
        value.IsSelected,
        value.SelectionJustification,
        value.Notes,
        value.RecordedByIssuer,
        value.RecordedBySubject,
        value.SelectedByIssuer,
        value.SelectedBySubject,
        value.SelectedAtUtc,
        value.CreatedAtUtc,
        value.UpdatedAtUtc,
        value.Lines.OrderBy(x => x.SortOrder).Select(line => new ProcurementQuotationLineDto(
            line.Id,
            line.RequisitionLineId,
            line.ItemCode,
            line.Description,
            line.Quantity,
            line.Unit,
            line.UnitRate,
            line.TaxPercent,
            line.LineSubtotal,
            line.LineTaxAmount,
            line.LineTotal,
            line.SortOrder)).ToArray());

    private static ProcurementResult<T> Failure<T>(string message, int statusCode) =>
        ProcurementResult<T>.Failure(message, statusCode);
}
