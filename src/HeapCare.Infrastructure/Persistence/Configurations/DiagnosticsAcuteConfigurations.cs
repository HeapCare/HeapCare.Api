using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeapCare.Infrastructure.Persistence.Configurations;

internal sealed class LabOrderConfiguration : IEntityTypeConfiguration<LabOrder>
{
    public void Configure(EntityTypeBuilder<LabOrder> b)
    {
        b.ToTable("lis_lab_orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.TestCode).HasMaxLength(40).IsRequired();
        b.Property(x => x.TestName).HasMaxLength(160).IsRequired();
        b.Property(x => x.Priority).HasMaxLength(24).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.SpecimenBarcode).HasMaxLength(64);
        b.Property(x => x.ResultSummary).HasMaxLength(1000);
        b.Property(x => x.AbnormalFlag).HasMaxLength(24);
        b.Property(x => x.OrderedBySubject).HasMaxLength(200).IsRequired();
        b.Property(x => x.VerifiedBySubject).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.OrderNumber }).IsUnique();
    }
}

internal sealed class ImagingOrderConfiguration : IEntityTypeConfiguration<ImagingOrder>
{
    public void Configure(EntityTypeBuilder<ImagingOrder> b)
    {
        b.ToTable("ris_imaging_orders");
        b.HasKey(x => x.Id);
        b.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.Modality).HasMaxLength(24).IsRequired();
        b.Property(x => x.StudyDescription).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.DicomStudyUid).HasMaxLength(128);
        b.Property(x => x.ReportImpression).HasMaxLength(1000);
        b.Property(x => x.OrderedBySubject).HasMaxLength(200).IsRequired();
        b.Property(x => x.VerifiedBySubject).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.OrderNumber }).IsUnique();
    }
}

internal sealed class BloodBankUnitConfiguration : IEntityTypeConfiguration<BloodBankUnit>
{
    public void Configure(EntityTypeBuilder<BloodBankUnit> b)
    {
        b.ToTable("blood_bank_units");
        b.HasKey(x => x.Id);
        b.Property(x => x.UnitNumber).HasMaxLength(48).IsRequired();
        b.Property(x => x.ComponentType).HasMaxLength(48).IsRequired();
        b.Property(x => x.AboGroup).HasMaxLength(8).IsRequired();
        b.Property(x => x.RhFactor).HasMaxLength(12).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.ReactionNotes).HasMaxLength(500);
        b.Property(x => x.RegisteredBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.UnitNumber }).IsUnique();
    }
}

internal sealed class EmergencyVisitConfiguration : IEntityTypeConfiguration<EmergencyVisit>
{
    public void Configure(EntityTypeBuilder<EmergencyVisit> b)
    {
        b.ToTable("ed_emergency_visits");
        b.HasKey(x => x.Id);
        b.Property(x => x.TriageAcuity).HasMaxLength(24).IsRequired();
        b.Property(x => x.ChiefComplaint).HasMaxLength(500).IsRequired();
        b.Property(x => x.AssignedBay).HasMaxLength(40);
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.Disposition).HasMaxLength(80);
        b.Property(x => x.TriagedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status });
    }
}

internal sealed class OtBookingConfiguration : IEntityTypeConfiguration<OtBooking>
{
    public void Configure(EntityTypeBuilder<OtBooking> b)
    {
        b.ToTable("ot_surgery_bookings");
        b.HasKey(x => x.Id);
        b.Property(x => x.TheatreRoom).HasMaxLength(48).IsRequired();
        b.Property(x => x.ProcedureName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.ChecklistNotes).HasMaxLength(500);
        b.Property(x => x.IntraOpNotes).HasMaxLength(1000);
        b.Property(x => x.BookedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.ScheduledStartUtc });
    }
}

internal sealed class IcuStayConfiguration : IEntityTypeConfiguration<IcuStay>
{
    public void Configure(EntityTypeBuilder<IcuStay> b)
    {
        b.ToTable("icu_stays");
        b.HasKey(x => x.Id);
        b.Property(x => x.BedCode).HasMaxLength(40).IsRequired();
        b.Property(x => x.UnitType).HasMaxLength(16).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.VentilatorMode).HasMaxLength(48);
        b.Property(x => x.LatestNotes).HasMaxLength(500);
        b.Property(x => x.AdmittedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.Status });
    }
}

internal sealed class SpecialtySessionConfiguration : IEntityTypeConfiguration<SpecialtySession>
{
    public void Configure(EntityTypeBuilder<SpecialtySession> b)
    {
        b.ToTable("specialty_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.SpecialtyType).HasMaxLength(48).IsRequired();
        b.Property(x => x.SessionSummary).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Status).HasMaxLength(24).IsRequired();
        b.Property(x => x.PerformedBySubject).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.HospitalId, x.PatientId });
    }
}
