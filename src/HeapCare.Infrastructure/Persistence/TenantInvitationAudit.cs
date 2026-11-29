namespace HeapCare.Infrastructure.Persistence;

/// <summary>
/// Append-only lifecycle history for tenant invitations. It contains only
/// invitation metadata and actor identity, never the one-time secret.
/// </summary>
public sealed class TenantInvitationAudit : TenantOwnedEntity
{
    public Guid InvitationId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string PreviousStatus { get; set; } = string.Empty;
    public string NewStatus { get; set; } = string.Empty;
    public string? ActorIssuer { get; set; }
    public string? ActorSubject { get; set; }
    public string Reason { get; set; } = string.Empty;
}
