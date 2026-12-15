using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AgentRunEntityConfiguration : IEntityTypeConfiguration<AgentRunEntity>
{
    public void Configure(EntityTypeBuilder<AgentRunEntity> builder)
    {
        builder.ToTable("agent_runs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.Property(x => x.VesselId).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.Status).IsRequired().HasConversion<int>();
        builder.Property(x => x.LeaseOwner).HasMaxLength(128);
        builder.Property(x => x.FailureCode).HasMaxLength(100);
        builder.Property(x => x.ReconciliationAttempts).IsRequired();

        // Concurrency token — PostgreSQL xmin: two executors (or an executor and a user cancel) cannot both win.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(x => new { x.OwnerUserId, x.Id });
        builder.HasIndex(x => new { x.Status, x.LeaseExpiresAt });

        builder.HasMany(x => x.Steps)
            .WithOne()
            .HasForeignKey(x => x.AgentRunId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
