using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class ToolInvocationEntityConfiguration : IEntityTypeConfiguration<ToolInvocationEntity>
{
    public void Configure(EntityTypeBuilder<ToolInvocationEntity> builder)
    {
        builder.ToTable("tool_invocations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ToolName).IsRequired().HasMaxLength(100);
        builder.Property(x => x.ToolVersion).IsRequired().HasMaxLength(32);
        builder.Property(x => x.ActionLevel).IsRequired().HasConversion<int>();
        builder.Property(x => x.ArgumentsHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.Status).IsRequired().HasConversion<int>();
        builder.Property(x => x.ResultCode).HasMaxLength(100);

        // One side effect per key, and one use per approval.
        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => x.ApprovalGrantId).IsUnique().HasFilter("\"ApprovalGrantId\" IS NOT NULL");
    }
}
