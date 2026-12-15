using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AssessmentExampleEntityConfiguration : IEntityTypeConfiguration<AssessmentExampleEntity>
{
    public void Configure(EntityTypeBuilder<AssessmentExampleEntity> builder)
    {
        builder.ToTable("assessment_examples");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.AssessmentId).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.Property(x => x.Language).IsRequired().HasMaxLength(8);
        builder.Property(x => x.Channel).IsRequired().HasConversion<int>();
        builder.Property(x => x.ProblemTextRedacted).IsRequired();
        builder.Property(x => x.VesselContextJson).IsRequired().HasColumnType("jsonb");
        builder.Property(x => x.ModelOutputJson).IsRequired().HasColumnType("jsonb");
        builder.Property(x => x.ModelId).IsRequired().HasMaxLength(128);
        builder.Property(x => x.OwnerEditedProposalJson).HasColumnType("jsonb");
        builder.Property(x => x.ProviderFindingJson).HasColumnType("jsonb");
        builder.Property(x => x.Outcome).HasMaxLength(64);
        builder.Property(x => x.ServiceRequestId);
        builder.Property(x => x.ConsentTextVersion).IsRequired().HasMaxLength(64);
        builder.Property(x => x.LabelStatus).IsRequired().HasConversion<int>();
        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasIndex(x => x.AssessmentId);
        builder.HasIndex(x => new { x.OwnerUserId, x.CreatedAtUtc });
        builder.HasIndex(x => x.LabelStatus);
    }
}
