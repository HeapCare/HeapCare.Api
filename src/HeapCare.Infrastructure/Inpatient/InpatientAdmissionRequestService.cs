using HeapCare.Application.Clinical;
using HeapCare.Application.Inpatient;
using HeapCare.Application.Tenancy;
using HeapCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Inpatient;

/// <summary>
/// Implements the OPD-linked admission recommendation and decision workflow.
/// Request submission requires both the independent membership permission/scope
/// and the shared, currently effective verified-clinician capability. Approval
/// creates an IPD episode in the same save/transaction as the decision evidence.
/// </summary>
public sealed class InpatientAdmissionRequestService(
    HeapCareDbContext db,
    ITenantRoleAssignmentContext roleAssignments,
    IClinicalPrivilegeAuthorizationService clinicalPrivilegeAuthorization,
    IHttpContextAccessor httpContextAccessor) : IInpatientAdmissionRequestService
{
    private const int MaximumReasonLength = 500;

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> CreateAsync(
        Guid hospitalId,
        InpatientAdmissionRequestInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestDto>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || input is null || input.EncounterId == Guid.Empty ||
            !IsValidReason(input.Reason) ||
            (input.RequestedDepartmentId.HasValue && input.RequestedDepartmentId.Value == Guid.Empty))
            return Failure<InpatientAdmissionRequestDto>(
                "A valid hospital, signed encounter and admission reason (1–500 characters) are required.", 400);

        var encounter = await db.OpdEncounters.AsNoTracking()
            .SingleOrDefaultAsync(value =>
                value.Id == input.EncounterId && value.HospitalId == hospitalId,
                cancellationToken);
        if (encounter is null)
            return NotFound<InpatientAdmissionRequestDto>();

        if (encounter.Status is not (OpdEncounterStatuses.Signed or OpdEncounterStatuses.Closed) ||
            encounter.SignedAtUtc is null ||
            string.IsNullOrWhiteSpace(encounter.SignedByIssuer) ||
            string.IsNullOrWhiteSpace(encounter.SignedBySubject))
            return Failure<InpatientAdmissionRequestDto>(
                "An admission request can only be submitted from a signed or closed OPD encounter.", 409);

        if (!SameActor(actor, encounter.SignedByIssuer, encounter.SignedBySubject))
            return Failure<InpatientAdmissionRequestDto>(
                "Only the clinician who signed the source OPD encounter can request its admission.", 403);

        if (!roleAssignments.CanAccessDepartment(
                InpatientPermissions.AdmissionRequest, hospitalId, encounter.DepartmentId))
            return NotFound<InpatientAdmissionRequestDto>();

        var hasClinicalPrivilege = await clinicalPrivilegeAuthorization.HasEffectivePrivilegeAsync(
            actor.Issuer,
            actor.Subject,
            hospitalId,
            encounter.DepartmentId,
            ClinicianCapabilityCodes.IpdAdmissionRequest,
            cancellationToken);
        if (!hasClinicalPrivilege)
            return Failure<InpatientAdmissionRequestDto>(
                "An active verified clinician identity, credential, assignment and IPD admission-request privilege are required.", 403);

        var isRegistered = await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(registration =>
            registration.HospitalId == hospitalId &&
            registration.PatientId == encounter.PatientId,
            cancellationToken);
        if (!isRegistered)
            return NotFound<InpatientAdmissionRequestDto>();

        if (input.RequestedDepartmentId.HasValue)
        {
            var requestedDepartmentExists = await db.Departments.AsNoTracking().AnyAsync(department =>
                department.Id == input.RequestedDepartmentId.Value &&
                department.HospitalId == hospitalId,
                cancellationToken);
            if (!requestedDepartmentExists)
                return NotFound<InpatientAdmissionRequestDto>();
        }

        var activeAdmissionExists = await db.InpatientAdmissions.AsNoTracking().AnyAsync(admission =>
            admission.HospitalId == hospitalId &&
            admission.PatientId == encounter.PatientId &&
            admission.Status == InpatientAdmissionStatuses.Active,
            cancellationToken);
        if (activeAdmissionExists)
            return Conflict<InpatientAdmissionRequestDto>(
                "The patient already has an active inpatient admission at this hospital.");

        var pendingRequestExists = await db.InpatientAdmissionRequests.AsNoTracking().AnyAsync(request =>
            request.HospitalId == hospitalId &&
            request.EncounterId == encounter.Id &&
            request.Status == InpatientAdmissionRequestStatuses.Pending,
            cancellationToken);
        if (pendingRequestExists)
            return Conflict<InpatientAdmissionRequestDto>(
                "A pending admission request already exists for this OPD encounter.");

        var now = DateTimeOffset.UtcNow;
        var request = new InpatientAdmissionRequest
        {
            HospitalId = hospitalId,
            PatientId = encounter.PatientId,
            EncounterId = encounter.Id,
            SourceDepartmentId = encounter.DepartmentId,
            RequestedDepartmentId = input.RequestedDepartmentId,
            Reason = input.Reason.Trim(),
            Status = InpatientAdmissionRequestStatuses.Pending,
            RequestedByIssuer = actor.Issuer.Trim(),
            RequestedBySubject = actor.Subject.Trim(),
            RequestedAtUtc = now
        };

        db.InpatientAdmissionRequests.Add(request);
        AddAudit(
            request,
            InpatientAdmissionRequestAuditEvents.Submitted,
            actor,
            request.Reason,
            admissionId: null,
            now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict<InpatientAdmissionRequestDto>(
                "The source encounter changed concurrently. Reload and submit again.");
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return Conflict<InpatientAdmissionRequestDto>(
                "A pending admission request or active inpatient admission already exists for this patient and encounter.");
        }

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admissionId: null));
    }

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestPage>> ListAsync(
        Guid hospitalId,
        InpatientAdmissionRequestPageRequest request,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestPage>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || request is null)
            return Failure<InpatientAdmissionRequestPage>(
                "A valid hospital and admission-request list query are required.", 400);

        var status = NormalizeStatus(request.Status);
        if (!string.IsNullOrWhiteSpace(request.Status) && status is null)
            return Failure<InpatientAdmissionRequestPage>(
                "Status must be Pending, Approved, Rejected or Cancelled.", 400);
        if (request.EncounterId == Guid.Empty)
            return Failure<InpatientAdmissionRequestPage>(
                "Encounter identifier must be a non-empty GUID.", 400);

        var readerScopes = roleAssignments.GetAuthorizedScopes(InpatientPermissions.Read)
            .Concat(roleAssignments.GetAuthorizedScopes(InpatientPermissions.AdmissionApprove))
            .ToArray();
        var requesterScopes = roleAssignments.GetAuthorizedScopes(InpatientPermissions.AdmissionRequest);
        var readerWide = HasWideHospitalScope(readerScopes, hospitalId);
        var readerDepartments = DepartmentScopes(readerScopes, hospitalId);
        var requesterWide = HasWideHospitalScope(requesterScopes, hospitalId);
        var requesterDepartments = DepartmentScopes(requesterScopes, hospitalId);

        var canReadOwn = requesterWide || requesterDepartments.Length > 0;
        if (!readerWide && readerDepartments.Length == 0 && !canReadOwn)
            return Failure<InpatientAdmissionRequestPage>("Hospital not found.", 404);

        var issuer = actor.Issuer.Trim();
        var subject = actor.Subject.Trim();
        var query = db.InpatientAdmissionRequests.AsNoTracking()
            .Where(value => value.HospitalId == hospitalId);

        if (status is not null)
            query = query.Where(value => value.Status == status);

        // Narrow the already hospital-scoped request query before paging. The
        // existing caller/scope predicate below remains the read authorization
        // boundary; EncounterId is a filter, never an authorization shortcut.
        if (request.EncounterId.HasValue)
            query = query.Where(value => value.EncounterId == request.EncounterId.Value);

        query = query.Where(value =>
            readerWide ||
            (readerDepartments.Length > 0 && readerDepartments.Contains(value.SourceDepartmentId)) ||
            (canReadOwn &&
             value.RequestedByIssuer == issuer &&
             value.RequestedBySubject == subject &&
             (requesterWide ||
              (requesterDepartments.Length > 0 &&
               requesterDepartments.Contains(value.SourceDepartmentId)))));

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.SafePage;
        var pageSize = request.SafePageSize;
        var items = await query
            .OrderByDescending(value => value.RequestedAtUtc)
            .ThenBy(value => value.Id)
            .Skip(request.Skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var requestIds = items.Select(value => value.Id).ToArray();
        var admissionLinks = await db.InpatientAdmissions.AsNoTracking()
            .Where(value => value.HospitalId == hospitalId &&
                            value.SourceAdmissionRequestId.HasValue &&
                            requestIds.Contains(value.SourceAdmissionRequestId.Value))
            .Select(value => new { RequestId = value.SourceAdmissionRequestId!.Value, value.Id })
            .ToDictionaryAsync(value => value.RequestId, value => value.Id, cancellationToken);

        var dtos = items.Select(value =>
            ToDto(value, admissionLinks.TryGetValue(value.Id, out var admissionId) ? admissionId : null))
            .ToArray();

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestPage>.Success(
            new InpatientAdmissionRequestPage(dtos, page, pageSize, totalCount));
    }

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> GetAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestDto>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty)
            return Failure<InpatientAdmissionRequestDto>(
                "A valid hospital and admission-request identifier are required.", 400);

        var request = await db.InpatientAdmissionRequests.AsNoTracking()
            .SingleOrDefaultAsync(value =>
                value.Id == requestId && value.HospitalId == hospitalId,
                cancellationToken);
        if (request is null || !CanReadRequest(request, actor))
            return NotFound<InpatientAdmissionRequestDto>();

        var admissionId = await db.InpatientAdmissions.AsNoTracking()
            .Where(value => value.HospitalId == hospitalId &&
                            value.SourceAdmissionRequestId == request.Id)
            .Select(value => (Guid?)value.Id)
            .SingleOrDefaultAsync(cancellationToken);

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admissionId));
    }

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> ApproveAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestDto>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty || input is null ||
            !IsValidReason(input.Reason))
            return Failure<InpatientAdmissionRequestDto>(
                "A valid hospital, request and approval reason (1–500 characters) are required.", 400);
        if (!roleAssignments.CanManageHospital(InpatientPermissions.AdmissionApprove, hospitalId))
            return NotFound<InpatientAdmissionRequestDto>();

        var request = await db.InpatientAdmissionRequests.SingleOrDefaultAsync(value =>
            value.Id == requestId && value.HospitalId == hospitalId,
            cancellationToken);
        if (request is null)
            return NotFound<InpatientAdmissionRequestDto>();

        if (SameActor(actor, request.RequestedByIssuer, request.RequestedBySubject))
            return Failure<InpatientAdmissionRequestDto>(
                "The admission requester cannot approve their own request.", 403);

        if (request.Status == InpatientAdmissionRequestStatuses.Approved)
            return await GetApprovedResultAsync(request, cancellationToken);

        if (request.Status != InpatientAdmissionRequestStatuses.Pending)
            return Conflict<InpatientAdmissionRequestDto>(
                "Only a pending admission request can be approved.");

        var isRegistered = await db.HospitalPatientRegistrations.AsNoTracking().AnyAsync(registration =>
            registration.HospitalId == hospitalId &&
            registration.PatientId == request.PatientId,
            cancellationToken);
        if (!isRegistered)
            return NotFound<InpatientAdmissionRequestDto>();

        var activeAdmissionExists = await db.InpatientAdmissions.AsNoTracking().AnyAsync(admission =>
            admission.HospitalId == hospitalId &&
            admission.PatientId == request.PatientId &&
            admission.Status == InpatientAdmissionStatuses.Active,
            cancellationToken);
        if (activeAdmissionExists)
            return Conflict<InpatientAdmissionRequestDto>(
                "The patient already has an active inpatient admission at this hospital.");

        var now = DateTimeOffset.UtcNow;
        var normalizedReason = input.Reason.Trim();
        var admission = new InpatientAdmission
        {
            HospitalId = hospitalId,
            PatientId = request.PatientId,
            SourceAdmissionRequestId = request.Id,
            Status = InpatientAdmissionStatuses.Active,
            AdmittedAtUtc = now
        };

        request.Status = InpatientAdmissionRequestStatuses.Approved;
        request.ApprovedAtUtc = now;
        request.ApprovedByIssuer = actor.Issuer.Trim();
        request.ApprovedBySubject = actor.Subject.Trim();
        request.ApprovalReason = normalizedReason;
        db.InpatientAdmissions.Add(admission);
        AddAudit(
            request,
            InpatientAdmissionRequestAuditEvents.Approved,
            actor,
            normalizedReason,
            admission.Id,
            now);
        AddAudit(
            request,
            InpatientAdmissionRequestAuditEvents.AdmissionCreated,
            actor,
            normalizedReason,
            admission.Id,
            now);

        try
        {
            // Both the decision and distinct IPD episode are one EF save. The
            // outer AuditEventMiddleware transaction commits them with HTTP
            // audit metadata or rolls the entire operation back.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return await ResolveConcurrentApprovalAsync(request.Id, hospitalId, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            return await ResolveConcurrentApprovalAsync(request.Id, hospitalId, cancellationToken);
        }

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admission.Id));
    }

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> RejectAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestDto>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty || input is null ||
            !IsValidReason(input.Reason))
            return Failure<InpatientAdmissionRequestDto>(
                "A valid hospital, request and rejection reason (1–500 characters) are required.", 400);
        if (!roleAssignments.CanManageHospital(InpatientPermissions.AdmissionApprove, hospitalId))
            return NotFound<InpatientAdmissionRequestDto>();

        var request = await db.InpatientAdmissionRequests.SingleOrDefaultAsync(value =>
            value.Id == requestId && value.HospitalId == hospitalId,
            cancellationToken);
        if (request is null)
            return NotFound<InpatientAdmissionRequestDto>();
        if (SameActor(actor, request.RequestedByIssuer, request.RequestedBySubject))
            return Failure<InpatientAdmissionRequestDto>(
                "The admission requester cannot reject their own request.", 403);
        if (request.Status != InpatientAdmissionRequestStatuses.Pending)
            return Conflict<InpatientAdmissionRequestDto>(
                "Only a pending admission request can be rejected.");

        var now = DateTimeOffset.UtcNow;
        var reason = input.Reason.Trim();
        request.Status = InpatientAdmissionRequestStatuses.Rejected;
        request.RejectedAtUtc = now;
        request.RejectedByIssuer = actor.Issuer.Trim();
        request.RejectedBySubject = actor.Subject.Trim();
        request.RejectionReason = reason;
        AddAudit(
            request,
            InpatientAdmissionRequestAuditEvents.Rejected,
            actor,
            reason,
            admissionId: null,
            now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict<InpatientAdmissionRequestDto>(
                "The admission request was decided concurrently. Reload to see the current decision.");
        }

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admissionId: null));
    }

    public async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> CancelAsync(
        Guid hospitalId,
        Guid requestId,
        InpatientAdmissionRequestDecisionInput input,
        InpatientActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsValidActor(actor))
            return Failure<InpatientAdmissionRequestDto>("A validated OIDC actor is required.", 401);
        if (hospitalId == Guid.Empty || requestId == Guid.Empty || input is null ||
            !IsValidReason(input.Reason))
            return Failure<InpatientAdmissionRequestDto>(
                "A valid hospital, request and cancellation reason (1–500 characters) are required.", 400);

        var request = await db.InpatientAdmissionRequests.SingleOrDefaultAsync(value =>
            value.Id == requestId && value.HospitalId == hospitalId,
            cancellationToken);
        if (request is null ||
            !roleAssignments.CanAccessDepartment(
                InpatientPermissions.AdmissionRequest, hospitalId, request.SourceDepartmentId))
            return NotFound<InpatientAdmissionRequestDto>();
        if (!SameActor(actor, request.RequestedByIssuer, request.RequestedBySubject))
            return Failure<InpatientAdmissionRequestDto>(
                "Only the requesting clinician can cancel the admission request.", 403);
        if (request.Status != InpatientAdmissionRequestStatuses.Pending)
            return Conflict<InpatientAdmissionRequestDto>(
                "Only a pending admission request can be cancelled.");

        var now = DateTimeOffset.UtcNow;
        var reason = input.Reason.Trim();
        request.Status = InpatientAdmissionRequestStatuses.Cancelled;
        request.CancelledAtUtc = now;
        request.CancelledByIssuer = actor.Issuer.Trim();
        request.CancelledBySubject = actor.Subject.Trim();
        request.CancellationReason = reason;
        AddAudit(
            request,
            InpatientAdmissionRequestAuditEvents.Cancelled,
            actor,
            reason,
            admissionId: null,
            now);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict<InpatientAdmissionRequestDto>(
                "The admission request was decided concurrently. Reload to see the current decision.");
        }

        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admissionId: null));
    }

    private async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> GetApprovedResultAsync(
        InpatientAdmissionRequest request,
        CancellationToken cancellationToken)
    {
        var admissionId = await db.InpatientAdmissions.AsNoTracking()
            .Where(value => value.HospitalId == request.HospitalId &&
                            value.SourceAdmissionRequestId == request.Id)
            .Select(value => (Guid?)value.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!admissionId.HasValue)
            return Conflict<InpatientAdmissionRequestDto>(
                "The approved request has no linked inpatient episode. Contact an administrator.");
        return InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>.Success(
            ToDto(request, admissionId));
    }

    private async Task<InpatientAdmissionRequestResult<InpatientAdmissionRequestDto>> ResolveConcurrentApprovalAsync(
        Guid requestId,
        Guid hospitalId,
        CancellationToken cancellationToken)
    {
        // SaveChanges uses a savepoint when called inside the audit middleware's
        // request transaction. Clear stale tracked state before reading the
        // winner's committed/effective decision.
        db.ChangeTracker.Clear();
        var request = await db.InpatientAdmissionRequests.AsNoTracking()
            .SingleOrDefaultAsync(value => value.Id == requestId && value.HospitalId == hospitalId,
                cancellationToken);
        if (request?.Status == InpatientAdmissionRequestStatuses.Approved)
            return await GetApprovedResultAsync(request, cancellationToken);
        return Conflict<InpatientAdmissionRequestDto>(
            "The admission request or patient admission changed concurrently. Reload before retrying.");
    }

    private bool CanReadRequest(InpatientAdmissionRequest request, InpatientActor actor)
    {
        if (roleAssignments.CanAccessDepartment(
                InpatientPermissions.Read, request.HospitalId, request.SourceDepartmentId) ||
            roleAssignments.CanManageHospital(
                InpatientPermissions.AdmissionApprove, request.HospitalId))
            return true;

        return SameActor(actor, request.RequestedByIssuer, request.RequestedBySubject) &&
               roleAssignments.CanAccessDepartment(
                   InpatientPermissions.AdmissionRequest,
                   request.HospitalId,
                   request.SourceDepartmentId);
    }

    private void AddAudit(
        InpatientAdmissionRequest request,
        string eventType,
        InpatientActor actor,
        string reason,
        Guid? admissionId,
        DateTimeOffset occurredAtUtc)
    {
        db.InpatientAdmissionRequestAudits.Add(new InpatientAdmissionRequestAudit
        {
            HospitalId = request.HospitalId,
            AdmissionRequestId = request.Id,
            PatientId = request.PatientId,
            EncounterId = request.EncounterId,
            AdmissionId = admissionId,
            EventType = eventType,
            ActorIssuer = actor.Issuer.Trim(),
            ActorSubject = actor.Subject.Trim(),
            Reason = reason.Trim(),
            CorrelationId = CurrentCorrelationId(),
            OccurredAtUtc = occurredAtUtc
        });
    }

    private string CurrentCorrelationId()
    {
        var correlationId = httpContextAccessor.HttpContext?.TraceIdentifier;
        if (string.IsNullOrWhiteSpace(correlationId))
            correlationId = Guid.NewGuid().ToString("N");
        return correlationId.Length <= 64 ? correlationId : correlationId[..64];
    }

    private static InpatientAdmissionRequestDto ToDto(
        InpatientAdmissionRequest request,
        Guid? admissionId) =>
        new(
            request.Id,
            request.HospitalId,
            request.PatientId,
            request.EncounterId,
            request.SourceDepartmentId,
            request.RequestedDepartmentId,
            request.Reason,
            request.Status,
            request.RequestedByIssuer,
            request.RequestedBySubject,
            request.RequestedAtUtc,
            request.ApprovedAtUtc,
            request.ApprovedByIssuer,
            request.ApprovedBySubject,
            request.ApprovalReason,
            request.RejectedAtUtc,
            request.RejectedByIssuer,
            request.RejectedBySubject,
            request.RejectionReason,
            request.CancelledAtUtc,
            request.CancelledByIssuer,
            request.CancelledBySubject,
            request.CancellationReason,
            admissionId);

    private static string? NormalizeStatus(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim().ToUpperInvariant() switch
            {
                "PENDING" => InpatientAdmissionRequestStatuses.Pending,
                "APPROVED" => InpatientAdmissionRequestStatuses.Approved,
                "REJECTED" => InpatientAdmissionRequestStatuses.Rejected,
                "CANCELLED" => InpatientAdmissionRequestStatuses.Cancelled,
                _ => null
            };

    private static bool HasWideHospitalScope(
        IEnumerable<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes.Any(scope =>
            scope.ScopeType == OrganizationScopeTypes.Tenant ||
            (scope.ScopeType == OrganizationScopeTypes.Hospital &&
             scope.HospitalId == hospitalId));

    private static Guid[] DepartmentScopes(
        IEnumerable<OrganizationScope> scopes,
        Guid hospitalId) =>
        scopes
            .Where(scope => scope.ScopeType == OrganizationScopeTypes.Department &&
                            scope.HospitalId == hospitalId &&
                            scope.DepartmentId.HasValue)
            .Select(scope => scope.DepartmentId!.Value)
            .Distinct()
            .ToArray();

    private static bool SameActor(InpatientActor actor, string? issuer, string? subject) =>
        string.Equals(actor.Issuer?.Trim(), issuer, StringComparison.Ordinal) &&
        string.Equals(actor.Subject?.Trim(), subject, StringComparison.Ordinal);

    private static bool IsValidActor(InpatientActor? actor) =>
        actor is not null &&
        !string.IsNullOrWhiteSpace(actor.Issuer) &&
        actor.Issuer.Trim().Length <= 255 &&
        !string.IsNullOrWhiteSpace(actor.Subject) &&
        actor.Subject.Trim().Length <= 255;

    private static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) &&
        reason.Trim().Length <= MaximumReasonLength;

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        return false;
    }

    private static InpatientAdmissionRequestResult<T> NotFound<T>() =>
        InpatientAdmissionRequestResult<T>.Failure("Inpatient admission request not found.", 404);

    private static InpatientAdmissionRequestResult<T> Conflict<T>(string message) =>
        InpatientAdmissionRequestResult<T>.Failure(message, 409);

    private static InpatientAdmissionRequestResult<T> Failure<T>(string message, int statusCode) =>
        InpatientAdmissionRequestResult<T>.Failure(message, statusCode);
}
