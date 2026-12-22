using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HeapCare.Application.Procurement;
using HeapCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HeapCare.Infrastructure.Procurement;

public static partial class ProcurementDomainSupport
{
    public static bool IsValidActor(ProcurementActor? actor) =>
        actor is not null &&
        !string.IsNullOrWhiteSpace(actor.Issuer) &&
        actor.Issuer.Trim().Length <= 255 &&
        !string.IsNullOrWhiteSpace(actor.Subject) &&
        actor.Subject.Trim().Length <= 255;

    public static bool SameActor(ProcurementActor actor, string? issuer, string? subject) =>
        !string.IsNullOrWhiteSpace(issuer) &&
        !string.IsNullOrWhiteSpace(subject) &&
        string.Equals(actor.Issuer.Trim(), issuer.Trim(), StringComparison.Ordinal) &&
        string.Equals(actor.Subject.Trim(), subject.Trim(), StringComparison.Ordinal);

    public static string? Normalize(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max ? null : value.Trim();

    public static string? NormalizeOptional(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : Normalize(value, max);

    public static string? NormalizeUpperCode(string? value, int max) =>
        Normalize(value, max)?.ToUpperInvariant();

    public static string DeriveItemCode(string? explicitCode, string description)
    {
        var normalized = NormalizeUpperCode(explicitCode, 64);
        if (normalized is not null)
            return normalized;

        var slug = NonAlphanumericRegex().Replace(description.Trim().ToUpperInvariant(), "-").Trim('-');
        if (slug.Length == 0)
            slug = "ITEM";
        return slug.Length <= 64 ? slug : slug[..64];
    }

    public static (decimal Subtotal, decimal TaxAmount, decimal Total) ComputeLinePricing(
        decimal quantity,
        decimal unitPrice,
        decimal taxPercent)
    {
        var subtotal = decimal.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
        var taxAmount = decimal.Round(subtotal * taxPercent / 100m, 2, MidpointRounding.AwayFromZero);
        return (subtotal, taxAmount, subtotal + taxAmount);
    }

    public static decimal ComputeStockDeductionCost(
        decimal currentQuantity,
        decimal currentTotalCost,
        decimal deductQuantity)
    {
        if (currentQuantity <= 0 || deductQuantity <= 0)
            return 0m;
        if (deductQuantity >= currentQuantity)
            return currentTotalCost;

        var unitCost = currentTotalCost / currentQuantity;
        var deductedCost = decimal.Round(deductQuantity * unitCost, 2, MidpointRounding.AwayFromZero);
        return Math.Min(currentTotalCost, Math.Max(0m, deductedCost));
    }

    public static string BuildLotFingerprint(
        string storeCode,
        Guid? departmentId,
        string itemCode,
        string batchNumber,
        string serialNumber,
        DateOnly? expiryDate)
    {
        var parts = new[]
        {
            storeCode,
            departmentId?.ToString("N") ?? string.Empty,
            itemCode,
            batchNumber,
            serialNumber,
            expiryDate?.ToString("yyyy-MM-dd") ?? string.Empty
        };

        var payload = string.Join("|", parts.Select(part => $"{part.Length}:{part}"));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash);
    }

    public static async Task AcquireAdvisoryLockAsync(
        HeapCareDbContext db,
        string lockKey,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                cancellationToken);
        }
    }

    public static void AddWorkflowAudit(
        HeapCareDbContext db,
        Guid tenantId,
        Guid hospitalId,
        string entityType,
        Guid entityId,
        string action,
        string? previousStatus,
        string newStatus,
        string? notes,
        ProcurementActor actor,
        DateTimeOffset occurredAtUtc)
    {
        db.ProcurementWorkflowAudits.Add(new ProcurementWorkflowAudit
        {
            TenantId = tenantId,
            HospitalId = hospitalId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            Notes = NormalizeOptional(notes, 500),
            ActorIssuer = actor.Issuer.Trim(),
            ActorSubject = actor.Subject.Trim(),
            OccurredAtUtc = occurredAtUtc
        });
    }

    public static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        return false;
    }

    public static bool IsForeignKeyViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
                return true;
        return false;
    }

    [GeneratedRegex("[^A-Z0-9]+")]
    private static partial Regex NonAlphanumericRegex();
}
