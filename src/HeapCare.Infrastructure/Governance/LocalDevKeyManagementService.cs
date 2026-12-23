using HeapCare.Application.Billing;
using HeapCare.Application.Governance;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HeapCare.Infrastructure.Governance;

internal sealed class LocalDevKeyManagementService(
    HeapCareDbContext dbContext) : IKeyManagementService
{
    public KeyEnvelopeMetadataDto GetActiveEnvelopeMetadata() =>
        new(
            ProviderName: "ProviderNeutral-LocalDevEnvelope",
            KeyEncryptionKeyId: "local-dev-kek-v1",
            KeyVersion: "v1-synthetic",
            IsLocalDevelopmentOnly: true,
            CustodyStatus: "LocalDevSyntheticOnly — Production KMS/HSM custody pending future legal entity");

    public async Task<GovernanceOperationResult<KeyCustodyAuditEventDto>> RecordKeyEventAsync(
        RecordKeyCustodyEventInput input,
        string actorSubject,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.EventType) || string.IsNullOrWhiteSpace(input.KeyId) || string.IsNullOrWhiteSpace(input.KeyVersion))
            return GovernanceOperationResult<KeyCustodyAuditEventDto>.BadRequest("kms.invalid_input", "EventType, KeyId, and KeyVersion are required.");

        var normalizedEvent = input.EventType.Trim();
        var requiresTwoPerson = normalizedEvent is "Recovery" or "Revocation" or "MasterKeyRotation";
        if (requiresTwoPerson)
        {
            if (string.IsNullOrWhiteSpace(input.SecondApproverSubject))
                return GovernanceOperationResult<KeyCustodyAuditEventDto>.Conflict("kms.two_person_required", $"Key custody event '{normalizedEvent}' requires a second approver.");
            if (string.Equals(input.SecondApproverSubject.Trim(), actorSubject, StringComparison.OrdinalIgnoreCase))
                return GovernanceOperationResult<KeyCustodyAuditEventDto>.Conflict("kms.self_approval_forbidden", "Two-person key custody prohibits self-approval.");
        }

        var entity = new KeyCustodyAuditEvent
        {
            EventType = normalizedEvent,
            KeyId = input.KeyId.Trim(),
            KeyVersion = input.KeyVersion.Trim(),
            ActorSubject = actorSubject,
            SecondApproverSubject = input.SecondApproverSubject?.Trim(),
            Notes = input.Notes?.Trim() ?? string.Empty,
            OccurredAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.KeyCustodyAuditEvents.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return GovernanceOperationResult<KeyCustodyAuditEventDto>.Created(new KeyCustodyAuditEventDto(
            entity.Id, entity.EventType, entity.KeyId, entity.KeyVersion,
            entity.ActorSubject, entity.SecondApproverSubject, entity.Notes, entity.OccurredAtUtc));
    }

    public async Task<GovernanceOperationResult<IReadOnlyList<KeyCustodyAuditEventDto>>> ListKeyEventsAsync(
        CancellationToken cancellationToken)
    {
        var list = await dbContext.KeyCustodyAuditEvents
            .AsNoTracking()
            .OrderByDescending(x => x.OccurredAtUtc)
            .Select(x => new KeyCustodyAuditEventDto(
                x.Id, x.EventType, x.KeyId, x.KeyVersion,
                x.ActorSubject, x.SecondApproverSubject, x.Notes, x.OccurredAtUtc))
            .ToListAsync(cancellationToken);
        return GovernanceOperationResult<IReadOnlyList<KeyCustodyAuditEventDto>>.Ok(list);
    }
}
