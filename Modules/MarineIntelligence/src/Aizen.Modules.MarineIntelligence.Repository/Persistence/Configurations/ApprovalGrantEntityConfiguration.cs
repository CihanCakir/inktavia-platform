using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class ApprovalGrantEntityConfiguration : IEntityTypeConfiguration<ApprovalGrantEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalGrantEntity> builder)
    {
        builder.ToTable("approval_grants");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.RunId).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.Property(x => x.ToolName).IsRequired().HasMaxLength(100);
        builder.Property(x => x.ToolVersion).IsRequired().HasMaxLength(16);
        builder.Property(x => x.ActionLevel).IsRequired().HasConversion<int>();
        builder.Property(x => x.ArgumentsHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.IdempotencyKey).IsRequired();
        builder.Property(x => x.ProposalVersion).IsRequired();
        builder.Property(x => x.GrantedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();
        builder.Property(x => x.Status).IsRequired().HasConversion<int>();
        builder.Property(x => x.Outcome).HasConversion<int?>();

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();

        // At most one Active grant per run (decision 3) — enforced by the database, not just application code.
        builder.HasIndex(x => x.RunId)
            .IsUnique()
            .HasDatabaseName("IX_approval_grants_RunId_Active")
            .HasFilter($"\"{nameof(ApprovalGrantEntity.Status)}\" = {(int)ApprovalGrantStatus.Active}");
    }
}
