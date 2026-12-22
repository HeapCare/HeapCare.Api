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
        Guid hospitalId,
        ProcurementRequisitionCreateInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementRequisitionDto>("A validated OIDC actor is required.", 401);

        if (hospitalId == Guid.Empty || input is null ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Manage, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);

        if (!await db.Hospitals.AnyAsync(x => x.Id == hospitalId, cancellationToken))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        var title = ProcurementDomainSupport.Normalize(input.Title, 200);
        if (input.Justification is not null && !string.IsNullOrWhiteSpace(input.Justification) &&
            ProcurementDomainSupport.Normalize(input.Justification, 1000) is null)
            return Failure<ProcurementRequisitionDto>("Justification must be at most 1000 characters.", 400);

        var justification = ProcurementDomainSupport.NormalizeOptional(input.Justification, 1000);
        if (title is null || input.Lines is null || input.Lines.Count is < 1 or > MaximumLines)
            return Failure<ProcurementRequisitionDto>(
                "A title and one to fifty requisition lines are required.", 400);

        var lines = new List<ProcurementRequisitionLine>(input.Lines.Count);
        for (var index = 0; index < input.Lines.Count; index++)
        {
            var line = input.Lines[index];
            var description = ProcurementDomainSupport.Normalize(line.Description, 300);
            var unit = ProcurementDomainSupport.Normalize(line.Unit, 40);
            if (!string.IsNullOrWhiteSpace(line.ItemCode) &&
                ProcurementDomainSupport.NormalizeUpperCode(line.ItemCode, 64) is null)
                return Failure<ProcurementRequisitionDto>("Line item code must be at most 64 characters.", 400);

            var itemCode = ProcurementDomainSupport.NormalizeUpperCode(line.ItemCode, 64);
            if (description is null || unit is null || line.Quantity <= 0 || line.Quantity > 1_000_000)
                return Failure<ProcurementRequisitionDto>(
                    "Each line requires a description, unit and positive quantity within the supported limit.", 400);

            lines.Add(new ProcurementRequisitionLine
            {
                TenantId = tenantId,
                HospitalId = hospitalId,
                ItemCode = itemCode,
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
            CreatedByIssuer = actor.Issuer.Trim(),
            CreatedBySubject = actor.Subject.Trim(),
            Lines = lines
        };
        db.ProcurementRequisitions.Add(requisition);
        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Requisition,
            requisition.Id,
            "Created",
            null,
            ProcurementRequisitionStatuses.Draft,
            requisition.Justification,
            actor,
            now);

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
        var normalizedStatus = ProcurementDomainSupport.NormalizeOptional(status, 24);
        if (normalizedStatus is not null && normalizedStatus is not (
            ProcurementRequisitionStatuses.Draft or
            ProcurementRequisitionStatuses.Submitted or
            ProcurementRequisitionStatuses.PendingApproval or
            ProcurementRequisitionStatuses.Approved or
            ProcurementRequisitionStatuses.Rejected or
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

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> GetAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken)
    {
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanAccessHospital(ProcurementRequisitionPermissions.Read, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        var requisition = await db.ProcurementRequisitions.AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.Id == requisitionId && x.HospitalId == hospitalId, cancellationToken);
        return requisition is null
            ? Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404)
            : ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> SubmitAsync(
        Guid hospitalId, Guid requisitionId, ProcurementActor actor, CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementRequisitionDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Manage, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"requisition:{tenantId}:{requisitionId}", cancellationToken);
        var requisition = await FindAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);
        if (requisition.Status is ProcurementRequisitionStatuses.PendingApproval or ProcurementRequisitionStatuses.Submitted)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status != ProcurementRequisitionStatuses.Draft)
            return Failure<ProcurementRequisitionDto>("Only a draft requisition can be submitted.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = requisition.Status;
        requisition.Status = ProcurementRequisitionStatuses.PendingApproval;
        requisition.SubmittedByIssuer = actor.Issuer.Trim();
        requisition.SubmittedBySubject = actor.Subject.Trim();
        requisition.SubmittedAtUtc = now;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Requisition,
            requisition.Id,
            "Submitted",
            previousStatus,
            requisition.Status,
            null,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> ApproveAsync(
        Guid hospitalId,
        Guid requisitionId,
        ProcurementRequisitionDecisionInput? input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementRequisitionDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Approve, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        var rawNotes = input?.Notes ?? input?.Reason;
        if (!string.IsNullOrWhiteSpace(rawNotes) &&
            ProcurementDomainSupport.Normalize(rawNotes, 500) is null)
            return Failure<ProcurementRequisitionDto>("Approval notes must be at most 500 characters.", 400);
        var notes = ProcurementDomainSupport.NormalizeOptional(rawNotes, 500);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"requisition:{tenantId}:{requisitionId}", cancellationToken);
        var requisition = await FindAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        if (ProcurementDomainSupport.SameActor(actor, requisition.CreatedByIssuer, requisition.CreatedBySubject) ||
            ProcurementDomainSupport.SameActor(actor, requisition.SubmittedByIssuer, requisition.SubmittedBySubject))
            return Failure<ProcurementRequisitionDto>(
                "The requisition creator or requester cannot approve their own requisition.", 403);

        if (requisition.Status == ProcurementRequisitionStatuses.Approved)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status is not (ProcurementRequisitionStatuses.PendingApproval or ProcurementRequisitionStatuses.Submitted))
            return Failure<ProcurementRequisitionDto>("Only a requisition pending approval can be approved.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = requisition.Status;
        requisition.Status = ProcurementRequisitionStatuses.Approved;
        requisition.DecidedByIssuer = actor.Issuer.Trim();
        requisition.DecidedBySubject = actor.Subject.Trim();
        requisition.DecidedAtUtc = now;
        requisition.DecisionNotes = notes;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Requisition,
            requisition.Id,
            "Approved",
            previousStatus,
            requisition.Status,
            notes,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> RejectAsync(
        Guid hospitalId,
        Guid requisitionId,
        ProcurementRequisitionDecisionInput? input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementRequisitionDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);
        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Approve, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        var reason = ProcurementDomainSupport.Normalize(input?.Reason ?? input?.Notes, 500);
        if (reason is null)
            return Failure<ProcurementRequisitionDto>("A rejection reason of one to 500 characters is required.", 400);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"requisition:{tenantId}:{requisitionId}", cancellationToken);
        var requisition = await FindAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        if (ProcurementDomainSupport.SameActor(actor, requisition.CreatedByIssuer, requisition.CreatedBySubject) ||
            ProcurementDomainSupport.SameActor(actor, requisition.SubmittedByIssuer, requisition.SubmittedBySubject))
            return Failure<ProcurementRequisitionDto>(
                "The requisition creator or requester cannot reject their own requisition.", 403);

        if (requisition.Status == ProcurementRequisitionStatuses.Rejected)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status is not (ProcurementRequisitionStatuses.PendingApproval or ProcurementRequisitionStatuses.Submitted))
            return Failure<ProcurementRequisitionDto>("Only a requisition pending approval can be rejected.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = requisition.Status;
        requisition.Status = ProcurementRequisitionStatuses.Rejected;
        requisition.DecidedByIssuer = actor.Issuer.Trim();
        requisition.DecidedBySubject = actor.Subject.Trim();
        requisition.DecidedAtUtc = now;
        requisition.DecisionNotes = reason;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Requisition,
            requisition.Id,
            "Rejected",
            previousStatus,
            requisition.Status,
            reason,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    public async Task<ProcurementRequisitionResult<ProcurementRequisitionDto>> CancelAsync(
        Guid hospitalId,
        Guid requisitionId,
        ProcurementRequisitionCancelInput input,
        ProcurementActor actor,
        CancellationToken cancellationToken)
    {
        if (!ProcurementDomainSupport.IsValidActor(actor))
            return Failure<ProcurementRequisitionDto>("A validated OIDC actor is required.", 401);
        if (db.CurrentTenantId is not Guid tenantId || tenantId == Guid.Empty)
            return Failure<ProcurementRequisitionDto>("A validated tenant context is required.", 403);

        var reason = ProcurementDomainSupport.Normalize(input?.Reason, 250);
        if (reason is null)
            return Failure<ProcurementRequisitionDto>("A cancellation reason of one to 250 characters is required.", 400);

        if (hospitalId == Guid.Empty || requisitionId == Guid.Empty ||
            !roleAssignments.CanManageHospital(ProcurementRequisitionPermissions.Manage, hospitalId))
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);

        await ProcurementDomainSupport.AcquireAdvisoryLockAsync(db, $"requisition:{tenantId}:{requisitionId}", cancellationToken);
        var requisition = await FindAsync(hospitalId, requisitionId, cancellationToken);
        if (requisition is null)
            return Failure<ProcurementRequisitionDto>("Procurement requisition not found.", 404);
        if (requisition.Status == ProcurementRequisitionStatuses.Cancelled)
            return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
        if (requisition.Status != ProcurementRequisitionStatuses.Draft)
            return Failure<ProcurementRequisitionDto>("Only a draft requisition can be cancelled.", 409);

        var now = DateTimeOffset.UtcNow;
        var previousStatus = requisition.Status;
        requisition.Status = ProcurementRequisitionStatuses.Cancelled;
        requisition.CancelReason = reason;

        ProcurementDomainSupport.AddWorkflowAudit(
            db,
            tenantId,
            hospitalId,
            ProcurementWorkflowEntityTypes.Requisition,
            requisition.Id,
            "Cancelled",
            previousStatus,
            requisition.Status,
            reason,
            actor,
            now);

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return Failure<ProcurementRequisitionDto>("The requisition changed concurrently. Reload and retry.", 409); }
        return ProcurementRequisitionResult<ProcurementRequisitionDto>.Success(ToDto(requisition));
    }

    private Task<ProcurementRequisition?> FindAsync(
        Guid hospitalId, Guid requisitionId, CancellationToken cancellationToken) =>
        db.ProcurementRequisitions.Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.Id == requisitionId && x.HospitalId == hospitalId, cancellationToken);

    private static ProcurementRequisitionDto ToDto(ProcurementRequisition value) => new(
        value.Id,
        value.HospitalId,
        value.RequisitionNumber,
        value.Title,
        value.Justification,
        value.Status,
        value.CreatedAtUtc,
        value.UpdatedAtUtc,
        value.Lines.OrderBy(x => x.SortOrder).Select(x => new ProcurementRequisitionLineDto(
            x.Id, x.Description, x.Quantity, x.Unit, x.SortOrder, x.ItemCode)).ToArray(),
        value.CreatedByIssuer,
        value.CreatedBySubject,
        value.SubmittedByIssuer,
        value.SubmittedBySubject,
        value.SubmittedAtUtc,
        value.DecidedByIssuer,
        value.DecidedBySubject,
        value.DecidedAtUtc,
        value.DecisionNotes,
        value.CancelReason);

    private static ProcurementRequisitionResult<T> Failure<T>(string message, int statusCode) =>
        ProcurementRequisitionResult<T>.Failure(message, statusCode);
}
