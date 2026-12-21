using HeapCare.Application.Procurement;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Procurement;

public sealed class ProcurementRequisitionService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments) : IProcurementRequisitionService
{
    private const int MaximumLines = 50;

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CreateAsync(
        Guid hospitalId, ProcurementRequisitionCreateInput input, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || input is null ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Manage, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);

        if (!await db.Hospitals.AnyAsync(x => x.Id == hospitalId, cancellationToken))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        var title = Normalize(input.Title, 200);
        var justification = NormalizeOptional(input.Justification, 1000);
        if (title is null || input.Lines is null || input.Lines.Count is < 1 or > MaximumLines)
            return Failure<ProcurementRequisitionDto>(
                "A title and one to fifty requisition lines are required.", 400);

        var lines = new List<ProcurementRequisitionLine>(input.Lines.Count);
        for (var index = 0; index < input.Lines.Count; index++)
        {
            var line = input.Lines[index];
            var description = Normalize(line.Description, 300);
            var unit = Normalize(line.Unit, 40);
            if (description is null || unit is null || line.Quantity <= 0 || line.Quantity > 1_000_000)
                return Failure<ProcurementRequisitionDto>(
                    "Each line requires a description, unit and positive quantity within the supported limit.", 400);

            lines.Add(new ProcurementRequisitionLine
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                Description = description,
                Quantity = decimal.Round(line.Quantity, 3),
                Unit = unit,
                SortOrder = index
            });
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var requisition = new ProcurementRequisition
        {
            Id = id,
            TenantId = tenantId,
            HospitalId = hospitalId,
            RequisitionNumber = $"PR-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}",
            Title = title,
            Justification = justification,
            Status = ProcurementRequisitionStatuses.Draft,
            Lines = lines
        };
        db.ProcurementRequisitions.Add(requisition);
        AddAudit("CreateProcurementRequisition", requisition.Id, 201);
        await db.SaveChangesAsync(cancellationToken);
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Created(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionPage>> ListAsync(
        Guid hospitalId, string? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementRequisitionPermissions.Read, hospitalId))
            return Failure<ProcurementRequisitionPage>("Procurement requisitions not found.", 404);

        page = page < 1 ? 1 : Math.Min(page, 2_000_000);
        pageSize = pageSize < 1 ? 25 : Math.Min(pageSize, 100);
        var normalizedStatus = NormalizeOptional(status, 24);
        if (normalizedStatus is not null && normalizedStatus is not (
            ProcurementRequisitionStatuses.Draft or
            ProcurementRequisitionStatuses.Submitted or
            ProcurementRequisitionStatuses.Cancelled))
            return Failure<ProcurementRequisitionPage>("The requisition status filter is invalid.", 400);

        var query = db.ProcurementRequisitions.AsNoTracking()
            .Include(x => x.Lines)
            .Where(x => x.HospitalId == hospitalId);
        if (normalizedStatus is not null)
            query = query.Where(x => x.Status == normalizedStatus);

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return ProcurementRequisitionResult<ProcurementRequisitionPage>.Success(new(
            items.Select(ToDto).ToArray(), page, pageSize, total));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> SubmitAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken)
    {
        var requisition = await FindManageableAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);
        if (requisition.Status == ProcurementRequisitionStatuses.Submitted)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status != ProcurementRequisitionStatuses.Draft)
            return Failure<ProcurementRequisitionDto>("Only a draft requisition can be submitted.", 409);

        requisition.Status = ProcurementRequisitionStatuses.Submitted;
        AddAudit("SubmitProcurementRequisition", requisition.Id, 200);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CancelAsync(
        Guid hospitalId, Guid requisitionId, ProcurementRequisitionCancelInput input,
        CancellationToken cancellationToken)
    {
        var reason = Normalize(input?.Reason, 250);
        if (reason is null)
            return Failure<ProcurementRequisitionDto>("A cancellation reason of one to 250 characters is required.", 400);

        var requisition = await FindManageableAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);
        if (requisition.Status == ProcurementRequisitionStatuses.Cancelled)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status != ProcurementRequisitionStatuses.Draft)
            return Failure<ProcurementRequisitionDto>("Only a draft requisition can be cancelled.", 409);

        requisition.Status = ProcurementRequisitionStatuses.Cancelled;
        requisition.CancelReason = reason;
        AddAudit("CancelProcurementRequisition", requisition.Id, 200);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    private async Task<ProcurementRequisition?> FindManageableAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Manage, hospitalId))
            return null;
        return await db.ProcurementRequisitions.Include(x => x.Lines).SingleOrDefaultAsync(
            x => x.Id == requisitionId && x.HospitalId == hospitalId, cancellationToken);
    }

    private void AddAudit(string action, Guid resourceId, int statusCode) => db.AuditEvents.Add(new AuditEvent
    {
        Action = action,
        ResourceType = "ProcurementRequisition",
        ResourceId = resourceId,
        HttpMethod = "POST",
        RouteTemplate = action switch
        {
            "CreateProcurementRequisition" => "/api/v1/hospitals/{hospitalId}/procurement/requisitions",
            "SubmitProcurementRequisition" => "/api/v1/hospitals/{hospitalId}/procurement/requisitions/{requisitionId}/submit",
            "CancelProcurementRequisition" => "/api/v1/hospitals/{hospitalId}/procurement/requisitions/{requisitionId}/cancel",
            _ => "/api/v1/hospitals/{hospitalId}/procurement/requisitions"
        },
        Outcome = "Succeeded",
        StatusCode = statusCode,
        CorrelationId = Guid.NewGuid().ToString("N")
    });

    private static ProcurementRequisitionDto ToDto(ProcurementRequisition value) => new(
        value.Id, value.HospitalId, value.RequisitionNumber, value.Title, value.Justification, value.Status,
        value.CreatedAtUtc, value.UpdatedAtUtc,
        value.Lines.OrderBy(x => x.SortOrder).Select(x => new ProcurementRequisitionLineDto(
            x.Id, x.Description, x.Quantity, x.Unit, x.SortOrder)).ToArray());

    private static string? Normalize(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max ? null : value.Trim();
    private static string? NormalizeOptional(string? value, int max) => Normalize(value, max);
    private static ProcurementRequisitionResult<T> Failure<T>(string message, int statusCode) =>
        ProcurementRequisitionResult<T>.Failure(message, statusCode);
}
