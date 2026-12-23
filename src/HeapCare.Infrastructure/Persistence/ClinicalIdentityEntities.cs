namespace HeapCare.Infrastructure.Persistence;

/// <summary>
/// Explicit association between one tenant-owned staff profile and one validated
/// global OIDC identity. This association grants no membership or permission.
/// </summary>
public sealed class StaffIdentityLink : TenantOwnedEntity
{
    public Guid StaffProfileId { get; set; }
    public Guid UserIdentityId { get; set; }
    public string Status { get; set; } = StaffIdentityLinkStatuses.Pending;
    public DateTimeOffset RequestedAtUtc { get; set; }
    public string RequestedByIssuer { get; set; } = string.Empty;
    public string RequestedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedByIssuer { get; set; }
    public string? ApprovedBySubject { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string? RevokedByIssuer { get; set; }
    public string? RevokedBySubject { get; set; }
    public string? ReasonCode { get; set; }
}

public static class StaffIdentityLinkStatuses
{
    public const string Pending = "Pending";
    public const string Active = "Active";
    public const string Revoked = "Revoked";
    public const string Rejected = "Rejected";
}

/// <summary>Metadata-only pointer to credential evidence stored in an approved restricted system.</summary>
public sealed class ProfessionalCredentialEvidence : TenantOwnedEntity
{
    public Guid StaffProfileId { get; set; }
    public string EvidenceReference { get; set; } = string.Empty;
    public string EvidenceType { get; set; } = string.Empty;
    public string IssuingAuthority { get; set; } = string.Empty;
    public string Status { get; set; } = CredentialEvidenceStatuses.Pending;
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public DateTimeOffset RegisteredAtUtc { get; set; }
    public string RegisteredByIssuer { get; set; } = string.Empty;
    public string RegisteredBySubject { get; set; } = string.Empty;
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? ReviewedByIssuer { get; set; }
    public string? ReviewedBySubject { get; set; }
    public DateTimeOffset? VerifiedAtUtc { get; set; }
    public string? VerifiedByIssuer { get; set; }
    public string? VerifiedBySubject { get; set; }
    public string? ReviewReasonCode { get; set; }
}

public static class CredentialEvidenceStatuses
{
    public const string NotSubmitted = "NotSubmitted";
    public const string PendingReview = "PendingReview";
    public const string Pending = "Pending";
    public const string Verified = "Verified";
    public const string Rejected = "Rejected";
    public const string Expired = "Expired";
    public const string Suspended = "Suspended";
    public const string Revoked = "Revoked";
}

/// <summary>
/// A hospital/department-scoped clinical capability grant. It is a record of
/// reviewed privilege state, not an authorization grant until policy approval
/// and runtime enforcement are delivered separately.
/// </summary>
public sealed class ClinicalPrivilege : TenantOwnedEntity
{
    public Guid StaffProfileId { get; set; }
    public Guid HospitalId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string CapabilityCode { get; set; } = string.Empty;
    public string Status { get; set; } = ClinicalPrivilegeStatuses.Pending;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveUntil { get; set; }
    public string GrantedByIssuer { get; set; } = string.Empty;
    public string GrantedBySubject { get; set; } = string.Empty;
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedByIssuer { get; set; }
    public string? ApprovedBySubject { get; set; }
    public string? RevokedByIssuer { get; set; }
    public string? RevokedBySubject { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public string? ReasonCode { get; set; }
}

public static class ClinicalPrivilegeStatuses
{
    public const string Pending = "Pending";
    public const string Active = "Active";
    public const string Suspended = "Suspended";
    public const string Revoked = "Revoked";
    public const string Expired = "Expired";
}
