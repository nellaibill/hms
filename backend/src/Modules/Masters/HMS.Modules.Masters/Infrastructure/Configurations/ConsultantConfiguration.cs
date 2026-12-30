using HMS.Modules.Masters.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HMS.Modules.Masters.Infrastructure.Configurations;

internal class ConsultantConfiguration : IEntityTypeConfiguration<Consultant>
{
    public void Configure(EntityTypeBuilder<Consultant> builder)
    {
        builder.ToTable("consultants");

        builder.HasKey(c => c.Id).HasName("pk_consultants");
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(c => c.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(c => c.ShortName).HasColumnName("short_name").HasMaxLength(40);
        builder.Property(c => c.DepartmentId).HasColumnName("department_id");
        builder.Property(c => c.Specialization).HasColumnName("specialization").HasMaxLength(150);
        builder.Property(c => c.IsActive).HasColumnName("is_active").IsRequired().HasDefaultValue(true);
        builder.Property(c => c.Priority).HasColumnName("priority");
        builder.Property(c => c.PhotoUrl).HasColumnName("photo_url").HasMaxLength(500);

        // Native Postgres text[] — Npgsql's EF Core provider maps List<string>/string[]
        // properties to array columns without needing a HasConversion; a value comparer is
        // required so EF's change tracker can tell two lists with the same contents apart from
        // a genuine mutation (the same reason any collection-typed property needs one).
        builder.Property(c => c.AvailableDays)
            .HasColumnName("available_days")
            .HasColumnType("text[]")
            .Metadata.SetValueComparer(new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<IReadOnlyList<string>>(
                (a, b) => a!.SequenceEqual(b!),
                a => a.Aggregate(0, (hash, day) => HashCode.Combine(hash, day.GetHashCode())),
                a => a.ToList()));

        builder.Property(c => c.VisitStartTime).HasColumnName("visit_start_time");
        builder.Property(c => c.VisitEndTime).HasColumnName("visit_end_time");
        builder.Property(c => c.VisitStartTime2).HasColumnName("visit_start_time_2");
        builder.Property(c => c.VisitEndTime2).HasColumnName("visit_end_time_2");

        builder.Property(c => c.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.UpdatedAt).HasColumnName("updated_at");
        builder.Property(c => c.UpdatedBy).HasColumnName("updated_by");
        builder.Property(c => c.IsDeleted).HasColumnName("is_deleted").IsRequired().HasDefaultValue(false);
        builder.Property(c => c.DeletedAt).HasColumnName("deleted_at");
        builder.Property(c => c.DeletedBy).HasColumnName("deleted_by");

        builder.Property<uint>("xmin").HasColumnName("xmin").IsRowVersion();

        builder.HasQueryFilter(c => !c.IsDeleted);

        // No uniqueness constraint on Name — unlike AppointmentType/ConsultationType, two
        // consultants legitimately can share a display name (e.g. two "Dr. Sharma"s); Code
        // used to be the disambiguator, and removing it doesn't make duplicate names an
        // error, just something the UI tells apart via Specialization instead (see
        // ConsultantSelect's own comment).
        builder.HasIndex(c => c.DepartmentId).HasDatabaseName("ix_consultants_department_id");

        // Same-module reference — a real DB-level FK is fine here (unlike the Patients/HR
        // cross-module references, which stay app-level-only per docs/Architecture.md §4).
        builder.HasOne<Department>()
            .WithMany()
            .HasForeignKey(c => c.DepartmentId)
            .HasConstraintName("fk_consultants_department_id")
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(c => c.ConsultationTypes)
            .WithOne()
            .HasForeignKey(ct => ct.ConsultantId)
            .HasConstraintName("fk_consultant_consultation_types_consultant_id")
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.ConsultationTypes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal class ConsultantConsultationTypeConfiguration : IEntityTypeConfiguration<ConsultantConsultationType>
{
    public void Configure(EntityTypeBuilder<ConsultantConsultationType> builder)
    {
        builder.ToTable("consultant_consultation_types");

        builder.HasKey(ct => ct.Id).HasName("pk_consultant_consultation_types");
        builder.Property(ct => ct.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(ct => ct.ConsultantId).HasColumnName("consultant_id").IsRequired();
        // App-level reference into ConsultationType — no DB FK, validated in ConsultantService
        // (see Domain/ConsultantConsultationType.cs).
        builder.Property(ct => ct.ConsultationTypeId).HasColumnName("consultation_type_id").IsRequired();
        builder.Property(ct => ct.ConsultantCharge).HasColumnName("consultant_charge").HasColumnType("numeric(10,2)");
        builder.Property(ct => ct.HospitalCharge).HasColumnName("hospital_charge").HasColumnType("numeric(10,2)");

        builder.HasIndex(ct => ct.ConsultantId).HasDatabaseName("ix_consultant_consultation_types_consultant_id");
        builder.HasIndex(ct => ct.ConsultationTypeId).HasDatabaseName("ix_consultant_consultation_types_consultation_type_id");
    }
}
