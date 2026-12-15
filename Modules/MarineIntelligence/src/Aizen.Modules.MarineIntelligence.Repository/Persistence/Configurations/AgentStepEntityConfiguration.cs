using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AgentStepEntityConfiguration : IEntityTypeConfiguration<AgentStepEntity>
{
    public void Configure(EntityTypeBuilder<AgentStepEntity> builder)
    {
        builder.ToTable("agent_steps");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Kind).IsRequired().HasConversion<int>();
        builder.Property(x => x.Status).IsRequired().HasConversion<int>();
        builder.Property(x => x.ResultCode).HasMaxLength(100);

        builder.HasIndex(x => new { x.AgentRunId, x.Sequence }).IsUnique();

        builder.HasOne(x => x.ToolInvocation)
            .WithOne()
            .HasForeignKey<ToolInvocationEntity>(x => x.AgentStepId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
