namespace HeapCare.Application.Wave3;

public static class Wave3Permissions
{
    public const string InsuranceManage = "insurance.claim.manage";
    public const string AccountingManage = "accounting.ledger.manage";
    public const string QualityManage = "quality.nabh.manage";
    public const string SafetyManage = "safety.incident.manage";
    public const string LegalManage = "legal.mlc.manage";
    public const string AnalyticsRead = "analytics.kpi.read";
    public const string WorkflowManage = "workflow.sla.manage";
    public const string DocumentManage = "document.template.manage";
    public const string SubscriptionManage = "commercial.subscription.manage";
}

public sealed record InsuranceClaimDto(Guid Id, Guid HospitalId, Guid PatientId, string PayerName, string SchemeType, string Status, decimal ClaimedAmount, decimal? ApprovedAmount, string? PreAuthNumber);
public sealed record CreateInsuranceClaimInput(Guid PatientId, string PayerName, string SchemeType, decimal ClaimedAmount, string? PreAuthNumber);
public sealed record DecideInsuranceClaimInput(string Status, decimal ApprovedAmount, string Notes);

public sealed record GlJournalEntryDto(Guid Id, Guid HospitalId, string JournalNumber, string AccountCode, decimal DebitAmount, decimal CreditAmount, string Narration, DateTimeOffset PostedAtUtc);
public sealed record PostGlJournalInput(string AccountCode, decimal DebitAmount, decimal CreditAmount, string Narration);

public sealed record QualityIndicatorDto(Guid Id, Guid HospitalId, string StandardCode, string IndicatorName, decimal CompliancePercent, string Findings, DateTimeOffset RecordedAtUtc);
public sealed record RecordQualityIndicatorInput(string StandardCode, string IndicatorName, decimal CompliancePercent, string Findings);

public sealed record SafetyEventDto(Guid Id, Guid HospitalId, string Category, string Severity, string Description, string Status, DateTimeOffset ReportedAtUtc);
public sealed record ReportSafetyEventInput(string Category, string Severity, string Description);

public sealed record MedicoLegalRecordDto(Guid Id, Guid HospitalId, Guid PatientId, string RecordType, string ReferenceNumber, string Summary, bool LegalHoldActive, DateTimeOffset RecordedAtUtc);
public sealed record CreateMedicoLegalRecordInput(Guid PatientId, string RecordType, string ReferenceNumber, string Summary, bool LegalHoldActive);

public sealed record HospitalKpiSummaryDto(Guid HospitalId, int RegisteredPatients, int ActiveAdmissions, int OpenLabOrders, int PendingInsuranceClaims, int OpenSafetyEvents);

public sealed record WorkflowSlaRuleDto(Guid Id, string ModuleCode, string TriggerEvent, int SlaMinutes, string EscalationRole, bool IsActive);
public sealed record CreateWorkflowSlaRuleInput(string ModuleCode, string TriggerEvent, int SlaMinutes, string EscalationRole);

public sealed record DocumentTemplateDto(Guid Id, string TemplateCode, string Title, string Locale, int VersionNumber, string BodyMarkdown, bool IsPublished);
public sealed record CreateDocumentTemplateInput(string TemplateCode, string Title, string Locale, string BodyMarkdown, bool PublishNow);

public sealed record TenantSubscriptionDto(Guid Id, Guid TenantId, string PlanCode, string BillingCycle, int MaxHospitals, int MaxUsers, string CommercialStatus);
public sealed record UpsertTenantSubscriptionInput(string PlanCode, string BillingCycle, int MaxHospitals, int MaxUsers, string CommercialStatus);

public sealed record Wave3Result<T>(bool IsSuccess, T? Value, string? Error, int StatusCode)
{
    public static Wave3Result<T> Ok(T value) => new(true, value, null, 200);
    public static Wave3Result<T> Created(T value) => new(true, value, null, 201);
    public static Wave3Result<T> Fail(string error, int statusCode = 400) => new(false, default, error, statusCode);
}

public interface IWave3PlatformService
{
    Task<Wave3Result<IReadOnlyList<InsuranceClaimDto>>> ListClaimsAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave3Result<InsuranceClaimDto>> CreateClaimAsync(Guid hospitalId, CreateInsuranceClaimInput input, string actor, CancellationToken ct);
    Task<Wave3Result<InsuranceClaimDto>> DecideClaimAsync(Guid hospitalId, Guid claimId, DecideInsuranceClaimInput input, string actor, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<GlJournalEntryDto>>> ListJournalEntriesAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave3Result<GlJournalEntryDto>> PostJournalEntryAsync(Guid hospitalId, PostGlJournalInput input, string actor, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<QualityIndicatorDto>>> ListQualityIndicatorsAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave3Result<QualityIndicatorDto>> RecordQualityIndicatorAsync(Guid hospitalId, RecordQualityIndicatorInput input, string actor, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<SafetyEventDto>>> ListSafetyEventsAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave3Result<SafetyEventDto>> ReportSafetyEventAsync(Guid hospitalId, ReportSafetyEventInput input, string actor, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<MedicoLegalRecordDto>>> ListMedicoLegalRecordsAsync(Guid hospitalId, CancellationToken ct);
    Task<Wave3Result<MedicoLegalRecordDto>> CreateMedicoLegalRecordAsync(Guid hospitalId, CreateMedicoLegalRecordInput input, string actor, CancellationToken ct);

    Task<Wave3Result<HospitalKpiSummaryDto>> GetHospitalKpiSummaryAsync(Guid hospitalId, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<WorkflowSlaRuleDto>>> ListSlaRulesAsync(CancellationToken ct);
    Task<Wave3Result<WorkflowSlaRuleDto>> CreateSlaRuleAsync(CreateWorkflowSlaRuleInput input, string actor, CancellationToken ct);

    Task<Wave3Result<IReadOnlyList<DocumentTemplateDto>>> ListTemplatesAsync(CancellationToken ct);
    Task<Wave3Result<DocumentTemplateDto>> CreateTemplateAsync(CreateDocumentTemplateInput input, string actor, CancellationToken ct);

    Task<Wave3Result<TenantSubscriptionDto?>> GetSubscriptionAsync(CancellationToken ct);
    Task<Wave3Result<TenantSubscriptionDto>> UpsertSubscriptionAsync(UpsertTenantSubscriptionInput input, string actor, CancellationToken ct);
}
