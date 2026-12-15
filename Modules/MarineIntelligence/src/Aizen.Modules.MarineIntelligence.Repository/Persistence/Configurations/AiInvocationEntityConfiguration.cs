using Aizen.Modules.MarineIntelligence.Domain.Entities.Usage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AiInvocationEntityConfiguration : IEntityTypeConfiguration<AiInvocationEntity>
{
    public void Configure(EntityTypeBuilder<AiInvocationEntity> builder)
    {
        builder.ToTable("ai_invocations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvocationId).IsRequired();
        builder.Property(x => x.Operation).IsRequired().HasConversion<int>();
        builder.Property(x => x.Provider).IsRequired().HasMaxLength(AiInvocationEntity.ProviderMaxLength);
        builder.Property(x => x.ModelId).IsRequired().HasMaxLength(AiInvocationEntity.ModelIdMaxLength);
        builder.Property(x => x.PromptId).HasMaxLength(AiInvocationEntity.PromptIdMaxLength);
        builder.Property(x => x.RunId).HasMaxLength(AiInvocationEntity.RunIdMaxLength);
        builder.Property(x => x.Feature).HasMaxLength(AiInvocationEntity.FeatureMaxLength);
        builder.Property(x => x.CorrelationId).HasMaxLength(AiInvocationEntity.CorrelationIdMaxLength);
        builder.Property(x => x.StartedAt).IsRequired();
        builder.Property(x => x.CostUsd).HasPrecision(18, 6);
        builder.Property(x => x.PricingVersion).HasMaxLength(AiInvocationEntity.PricingVersionMaxLength);
        builder.Property(x => x.Outcome).IsRequired().HasConversion<int>();
        builder.Property(x => x.ErrorCode).HasMaxLength(AiInvocationEntity.ErrorCodeMaxLength);

        // A record is written at most once, even if a caller retries the recorder.
        builder.HasIndex(x => x.InvocationId).IsUnique();
        builder.HasIndex(x => x.RunId);
        builder.HasIndex(x => new { x.UserId, x.StartedAt });
        builder.HasIndex(x => x.StartedAt);
    }
}
