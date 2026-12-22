using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class InsuranceClaimConfiguration : IEntityTypeConfiguration<InsuranceClaim>
{
    public void Configure(EntityTypeBuilder<InsuranceClaim> b)
    {
        b.ToTable("insurance_claims");
        b.HasKey(x => x.Id);
        b.Property(x => x.PayerName).HasMaxLength(160).IsRequired();
        b.Property(x => x.SchemeType).HasMaxLength(48).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.PreAuthNumber).HasMaxLength(64);
        b.Property(x => x.DecisionNotes).HasMaxLength(500);
        b.Property(x => x.SubmittedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status });
    }
}

internal sealed class GlJournalEntryConfiguration : IEntityTypeConfiguration<GlJournalEntry>
{
    public void Configure(EntityTypeBuilder<GlJournalEntry> b)
    {
        b.ToTable("gl_journal_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.JournalNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.AccountCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.Narration).HasMaxLength(500).IsRequired();
        b.Property(x => x.PostedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.JournalNumber }).IsUnique();
    }
}

internal sealed class QualityAuditIndicatorConfiguration : IEntityTypeConfiguration<QualityAuditIndicator>
{
    public void Configure(EntityTypeBuilder<QualityAuditIndicator> b)
    {
        b.ToTable("quality_audit_indicators");
        b.HasKey(x => x.Id);
        b.Property(x => x.StandardCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.IndicatorName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Findings).HasMaxLength(1000).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class SafetyInfectionEventConfiguration : IEntityTypeConfiguration<SafetyInfectionEvent>
{
    public void Configure(EntityTypeBuilder<SafetyInfectionEvent> b)
    {
        b.ToTable("safety_infection_events");
        b.HasKey(x => x.Id);
        b.Property(x => x.Category).HasMaxLength(32).IsRequired();
        b.Property(x => x.Severity).HasMaxLength(24).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.ReportedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class MedicoLegalRecordConfiguration : IEntityTypeConfiguration<MedicoLegalRecord>
{
    public void Configure(EntityTypeBuilder<MedicoLegalRecord> b)
    {
        b.ToTable("medico_legal_records");
        b.HasKey(x => x.Id);
        b.Property(x => x.RecordType).HasMaxLength(32).IsRequired();
        b.Property(x => x.ReferenceNumber).HasMaxLength(64).IsRequired();
        b.Property(x => x.Summary).HasMaxLength(1000).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.ReferenceNumber }).IsUnique();
    }
}

internal sealed class WorkflowSlaRuleConfiguration : IEntityTypeConfiguration<WorkflowSlaRule>
{
    public void Configure(EntityTypeBuilder<WorkflowSlaRule> b)
    {
        b.ToTable("workflow_sla_rules");
        b.HasKey(x => x.Id);
        b.Property(x => x.ModuleCode).HasMaxLength(24).IsRequired();
        b.Property(x => x.TriggerEvent).HasMaxLength(80).IsRequired();
        b.Property(x => x.EscalationRole).HasMaxLength(80).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class DocumentTemplateRecordConfiguration : IEntityTypeConfiguration<DocumentTemplateRecord>
{
    public void Configure(EntityTypeBuilder<DocumentTemplateRecord> b)
    {
        b.ToTable("document_template_records");
        b.HasKey(x => x.Id);
        b.Property(x => x.TemplateCode).HasMaxLength(64).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Locale).HasMaxLength(16).IsRequired();
        b.Property(x => x.BodyMarkdown).HasMaxLength(8000).IsRequired();
        b.Property(x => x.AuthorSubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.TemplateCode, x.Locale, x.VersionNumber }).IsUnique();
    }
}

internal sealed class TenantSubscriptionPlanConfiguration : IEntityTypeConfiguration<TenantSubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<TenantSubscriptionPlan> b)
    {
        b.ToTable("tenant_subscription_plans");
        b.HasKey(x => x.Id);
        b.Property(x => x.PlanCode).HasMaxLength(48).IsRequired();
        b.Property(x => x.BillingCycle).HasMaxLength(24).IsRequired();
        b.Property(x => x.CommercialStatus).HasMaxLength(32).IsRequired();
        b.Property(x => x.UpdatedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}
