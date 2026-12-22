namespace HeapCare.Infrastructure.Persistence;

public sealed class InsuranceClaim : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string PayerName { get; set; } = string.Empty;
    public string SchemeType { get; set; } = string.Empty;
    public string Status { get; set; } = "Submitted";
    public decimal ClaimedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public string? PreAuthNumber { get; set; }
    public string? DecisionNotes { get; set; }
    public string SubmittedBySubject { get; set; } = string.Empty;
}

public sealed class GlJournalEntry : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string JournalNumber { get; set; } = string.Empty;
    public string AccountCode { get; set; } = string.Empty;
    public decimal DebitAmount { get; set; }
    public decimal CreditAmount { get; set; }
    public string Narration { get; set; } = string.Empty;
    public DateTimeOffset PostedAtUtc { get; set; }
    public string PostedBySubject { get; set; } = string.Empty;
}

public sealed class QualityAuditIndicator : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string StandardCode { get; set; } = string.Empty;
    public string IndicatorName { get; set; } = string.Empty;
    public decimal CompliancePercent { get; set; }
    public string Findings { get; set; } = string.Empty;
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedBySubject { get; set; } = string.Empty;
}

public sealed class SafetyInfectionEvent : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Severity { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public DateTimeOffset ReportedAtUtc { get; set; }
    public string ReportedBySubject { get; set; } = string.Empty;
}

public sealed class MedicoLegalRecord : TenantOwnedEntity
{
    public Guid HospitalId { get; set; }
    public Guid PatientId { get; set; }
    public string RecordType { get; set; } = string.Empty;
    public string ReferenceNumber { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public bool LegalHoldActive { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedBySubject { get; set; } = string.Empty;
}

public sealed class WorkflowSlaRule : TenantOwnedEntity
{
    public string ModuleCode { get; set; } = string.Empty;
    public string TriggerEvent { get; set; } = string.Empty;
    public int SlaMinutes { get; set; }
    public string EscalationRole { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public string CreatedBySubject { get; set; } = string.Empty;
}

public sealed class DocumentTemplateRecord : TenantOwnedEntity
{
    public string TemplateCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Locale { get; set; } = "en-IN";
    public int VersionNumber { get; set; } = 1;
    public string BodyMarkdown { get; set; } = string.Empty;
    public bool IsPublished { get; set; }
    public string AuthorSubject { get; set; } = string.Empty;
}

public sealed class TenantSubscriptionPlan : TenantOwnedEntity
{
    public string PlanCode { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = "Annual";
    public int MaxHospitals { get; set; }
    public int MaxUsers { get; set; }
    public string CommercialStatus { get; set; } = "Trial";
    public string UpdatedBySubject { get; set; } = string.Empty;
}
