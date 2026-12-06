using HMS.Modules.Patients.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HMS.Modules.Patients.Infrastructure.Configurations;

/// <summary>Maps <see cref="OpdTokenCounter"/> to patients.opd_token_counters (ADR-199). The
/// composite key is what INSERT … ON CONFLICT in PatientVisitRepository.NextTokenNumberAsync
/// relies on.</summary>
internal class OpdTokenCounterConfiguration : IEntityTypeConfiguration<OpdTokenCounter>
{
    public void Configure(EntityTypeBuilder<OpdTokenCounter> builder)
    {
        builder.ToTable("opd_token_counters");

        builder.HasKey(c => new { c.TokenDate, c.ConsultantId, c.Queue }).HasName("pk_opd_token_counters");
        builder.Property(c => c.TokenDate).HasColumnName("token_date");
        builder.Property(c => c.ConsultantId).HasColumnName("consultant_id");
        builder.Property(c => c.Queue).HasColumnName("queue").HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.LastNumber).HasColumnName("last_number").IsRequired();
    }
}
