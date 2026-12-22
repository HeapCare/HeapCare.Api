using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class MpiMergeRequestConfiguration : IEntityTypeConfiguration<MpiMergeRequest>
{
    public void Configure(EntityTypeBuilder<MpiMergeRequest> b)
    {
        b.ToTable("mpi_merge_requests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.RequestedBySubject).HasMaxLength(200).IsRequired();
        b.Property(x => x.ReviewedBySubject).HasMaxLength(200);
        b.Property(x => x.ReviewNotes).HasMaxLength(500);
    }
}

internal sealed class AppointmentWaitlistEntryConfiguration : IEntityTypeConfiguration<AppointmentWaitlistEntry>
{
    public void Configure(EntityTypeBuilder<AppointmentWaitlistEntry> b)
    {
        b.ToTable("appointment_waitlist_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Priority).HasMaxLength(24).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class PatientCommunicationLogConfiguration : IEntityTypeConfiguration<PatientCommunicationLog>
{
    public void Configure(EntityTypeBuilder<PatientCommunicationLog> b)
    {
        b.ToTable("patient_communication_logs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasMaxLength(24).IsRequired();
        b.Property(x => x.PurposeCode).HasMaxLength(48).IsRequired();
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.LoggedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class TelemedicineSessionConfiguration : IEntityTypeConfiguration<TelemedicineSession>
{
    public void Configure(EntityTypeBuilder<TelemedicineSession> b)
    {
        b.ToTable("telemedicine_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.ClinicianSubject).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class InteroperabilityExchangeMessageConfiguration : IEntityTypeConfiguration<InteroperabilityExchangeMessage>
{
    public void Configure(EntityTypeBuilder<InteroperabilityExchangeMessage> b)
    {
        b.ToTable("interoperability_exchange_messages");
        b.HasKey(x => x.Id);
        b.Property(x => x.Standard).HasMaxLength(24).IsRequired();
        b.Property(x => x.Direction).HasMaxLength(24).IsRequired();
        b.Property(x => x.ResourceType).HasMaxLength(64).IsRequired();
        b.Property(x => x.ExternalRef).HasMaxLength(128).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class HrRosterEntryConfiguration : IEntityTypeConfiguration<HrRosterEntry>
{
    public void Configure(EntityTypeBuilder<HrRosterEntry> b)
    {
        b.ToTable("hr_roster_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.StaffSubject).HasMaxLength(200).IsRequired();
        b.Property(x => x.ShiftCode).HasMaxLength(24).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class PatientPortalLinkRequestConfiguration : IEntityTypeConfiguration<PatientPortalLinkRequest>
{
    public void Configure(EntityTypeBuilder<PatientPortalLinkRequest> b)
    {
        b.ToTable("patient_portal_link_requests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasMaxLength(24).IsRequired();
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.RequestedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class AiAssistSuggestionConfiguration : IEntityTypeConfiguration<AiAssistSuggestion>
{
    public void Configure(EntityTypeBuilder<AiAssistSuggestion> b)
    {
        b.ToTable("ai_assist_suggestions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Category).HasMaxLength(48).IsRequired();
        b.Property(x => x.SuggestionText).HasMaxLength(1000).IsRequired();
        b.Property(x => x.HumanReviewStatus).HasMaxLength(24).IsRequired();
        b.Property(x => x.ReviewedBySubject).HasMaxLength(200);
        b.Property(x => x.ReviewNotes).HasMaxLength(500);
        b.Property(x => x.CreatedBySubject).HasMaxLength(200).IsRequired();
    }
}

internal sealed class IotDeviceReadingConfiguration : IEntityTypeConfiguration<IotDeviceReading>
{
    public void Configure(EntityTypeBuilder<IotDeviceReading> b)
    {
        b.ToTable("iot_device_readings");
        b.HasKey(x => x.Id);
        b.Property(x => x.DeviceCode).HasMaxLength(64).IsRequired();
        b.Property(x => x.MetricType).HasMaxLength(48).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(24).IsRequired();
        b.Property(x => x.ReviewStatus).HasMaxLength(32).IsRequired();
        b.Property(x => x.RecordedBySubject).HasMaxLength(200).IsRequired();
    }
}
