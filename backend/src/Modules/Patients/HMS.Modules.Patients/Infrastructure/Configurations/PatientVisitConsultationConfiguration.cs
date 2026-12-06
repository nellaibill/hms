using HMS.Modules.Patients.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HMS.Modules.Patients.Infrastructure.Configurations;

/// <summary>Maps <see cref="PatientVisitConsultation"/> to patients.patient_visit_consultations
/// — a 1:many child of PatientVisit.</summary>
internal class PatientVisitConsultationConfiguration : IEntityTypeConfiguration<PatientVisitConsultation>
{
    public void Configure(EntityTypeBuilder<PatientVisitConsultation> builder)
    {
        builder.ToTable("patient_visit_consultations");

        builder.HasKey(c => c.Id).HasName("pk_patient_visit_consultations");
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.VisitId).HasColumnName("visit_id").IsRequired();

        // App-level references into Masters' reference data (Department/Consultant/
        // ConsultationType) — no DB-level FK, see PatientVisitConfiguration's comment.
        builder.Property(c => c.DepartmentId).HasColumnName("department_id").IsRequired();
        builder.Property(c => c.ConsultantId).HasColumnName("consultant_id").IsRequired();
        builder.Property(c => c.ConsultationTypeId).HasColumnName("consultation_type_id");

        builder.Property(c => c.AppointmentTime).HasColumnName("appointment_time").IsRequired();
        builder.Property(c => c.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.AutoCompletedFrom).HasColumnName("auto_completed_from").HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.AutoCompletedAt).HasColumnName("auto_completed_at");

        // OPD token (ADR-199). The unique index is a safety net under the counter table: no two
        // lines can ever hold the same token of one consultant's queue on one day.
        builder.Property(c => c.TokenDate).HasColumnName("token_date");
        builder.Property(c => c.TokenQueue).HasColumnName("token_queue").HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TokenNumber).HasColumnName("token_number");
        builder.HasIndex(c => new { c.TokenDate, c.ConsultantId, c.TokenQueue, c.TokenNumber })
            .IsUnique()
            .HasFilter("token_number IS NOT NULL")
            .HasDatabaseName("ux_patient_visit_consultations_token");

        builder.HasIndex(c => c.VisitId).HasDatabaseName("ix_patient_visit_consultations_visit_id");
        builder.HasIndex(c => c.AppointmentTime).HasDatabaseName("ix_patient_visit_consultations_appointment_time");

        // The nightly day-close job's lookup: still-open lines dated before today (ADR-110).
        builder.HasIndex(c => new { c.Status, c.AppointmentTime }).HasDatabaseName("ix_patient_visit_consultations_status_appointment_time");
    }
}
