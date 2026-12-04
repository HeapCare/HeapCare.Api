namespace HeapCare.Application.Clinical;

public static class ClinicianIdentityPermissions
{
    // Reserved policy names only. No existing tenant role is granted these permissions.
    public const string Read = "clinician.identity.read";
    public const string LinkRequest = "clinician.identity.link.request";
    public const string LinkApprove = "clinician.identity.link.approve";
    public const string CredentialRead = "clinician.credential.read";
    public const string CredentialManage = "clinician.credential.manage";
    public const string PrivilegeRead = "clinician.privilege.read";
    public const string PrivilegeManage = "clinician.privilege.manage";
}

public static class ClinicianCapabilityCodes
{
    public const string OpdEncounterSign = "opd.encounter.sign";
    public const string OpdEncounterAmend = "opd.encounter.amend";
    public const string IpdAdmissionRequest = "ipd.admission.request";
}
 
public interface IClinicalPrivilegeAuthorizationService
{
    Task<bool> HasEffectivePrivilegeAsync(
        string issuer,
        string subject,
        Guid hospitalId,
        Guid departmentId,
        string capabilityCode,
        CancellationToken cancellationToken);
}

public sealed record ClinicianIdentityLinkCreateInput(Guid UserIdentityId, string ReasonCode);
public sealed record CredentialEvidenceCreateInput(
    string EvidenceReference,
    string EvidenceType,
    string IssuingAuthority,
    DateOnly? ValidFrom,
    DateOnly? ValidUntil);
public sealed record CredentialEvidenceReviewInput(bool Verified, string ReasonCode);
public sealed record CredentialEvidenceRevokeInput(string ReasonCode);
public sealed record ClinicalPrivilegeCreateInput(
    Guid HospitalId,
    Guid? DepartmentId,
    string CapabilityCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveUntil,
    string ReasonCode);
public sealed record ClinicalPrivilegeReviewInput(string Status, string ReasonCode);

public sealed record ClinicianIdentityLinkRequest(Guid StaffProfileId, Guid UserIdentityId, string ReasonCode);
public sealed record ClinicianIdentityLinkReview(string ReasonCode);
public sealed record CredentialEvidenceRegisterRequest(
    Guid StaffProfileId,
    string EvidenceReference,
    string EvidenceType,
    string IssuingAuthority,
    DateOnly? ValidFrom,
    DateOnly? ValidUntil);
public sealed record CredentialEvidenceReviewRequest(string ReasonCode);
public sealed record ClinicalPrivilegeRequest(
    Guid StaffProfileId,
    Guid HospitalId,
    Guid? DepartmentId,
    string CapabilityCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveUntil,
    string ReasonCode);
public sealed record ClinicalPrivilegeReviewRequest(string ReasonCode);

public sealed record ClinicianIdentityLinkDto(
    Guid Id, Guid StaffProfileId, Guid UserIdentityId, string Status,
    DateTimeOffset RequestedAtUtc, DateTimeOffset? ApprovedAtUtc, string? ReasonCode);
public sealed record CredentialEvidenceDto(
    Guid Id, Guid StaffProfileId, string EvidenceType, string IssuingAuthority,
    string Status, DateOnly? ValidFrom, DateOnly? ValidUntil, DateTimeOffset? VerifiedAtUtc,
    string? ReviewReasonCode);
public sealed record ClinicalPrivilegeDto(
    Guid Id, Guid StaffProfileId, Guid HospitalId, Guid? DepartmentId,
    string CapabilityCode, string Status, DateOnly EffectiveFrom, DateOnly? EffectiveUntil,
    DateTimeOffset? RevokedAtUtc, string? ReasonCode);

public sealed record ClinicianIdentityResult<T>(T? Value, string? Error, int StatusCode)
{
    public bool IsSuccess => Error is null;
    public static ClinicianIdentityResult<T> Success(T value) => new(value, null, 200);
    public static ClinicianIdentityResult<T> Failure(string error, int statusCode) => new(default, error, statusCode);
}

public sealed record CurrentStaffContextDto(
    Guid StaffProfileId,
    IReadOnlyList<CurrentStaffAssignmentDto> Assignments);

public sealed record CurrentStaffAssignmentDto(
    Guid HospitalId,
    Guid? DepartmentId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public interface IClinicianIdentityService
{
    Task<ClinicianIdentityResult<CurrentStaffContextDto>> GetCurrentStaffContextAsync(CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RequestLinkAsync(ClinicianIdentityLinkRequest input, CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> ApproveLinkAsync(Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RejectLinkAsync(Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicianIdentityLinkDto>> RevokeLinkAsync(Guid staffId, Guid linkId, ClinicianIdentityLinkReview input, CancellationToken ct);
    Task<ClinicianIdentityResult<CredentialEvidenceDto>> RegisterEvidenceAsync(CredentialEvidenceRegisterRequest input, CancellationToken ct);
    Task<ClinicianIdentityResult<CredentialEvidenceDto>> ReviewEvidenceAsync(Guid staffId, Guid evidenceId, bool verified, CredentialEvidenceReviewRequest input, CancellationToken ct);
    Task<ClinicianIdentityResult<CredentialEvidenceDto>> RevokeEvidenceAsync(Guid staffId, Guid evidenceId, CredentialEvidenceReviewRequest input, CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> RequestPrivilegeAsync(ClinicalPrivilegeRequest input, CancellationToken ct);
    Task<ClinicianIdentityResult<ClinicalPrivilegeDto>> ReviewPrivilegeAsync(Guid staffId, Guid privilegeId, string status, ClinicalPrivilegeReviewRequest input, CancellationToken ct);
    Task<IReadOnlyList<ClinicianIdentityLinkDto>> ListLinksAsync(Guid staffId, CancellationToken ct);
    Task<IReadOnlyList<CredentialEvidenceDto>> ListEvidenceAsync(Guid staffId, CancellationToken ct);
    Task<IReadOnlyList<ClinicalPrivilegeDto>> ListPrivilegesAsync(Guid staffId, CancellationToken ct);
}
