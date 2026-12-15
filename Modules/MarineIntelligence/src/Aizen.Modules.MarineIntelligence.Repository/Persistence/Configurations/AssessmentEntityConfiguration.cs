using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AssessmentEntityConfiguration : IEntityTypeConfiguration<AssessmentEntity>
{
    public void Configure(EntityTypeBuilder<AssessmentEntity> builder)
    {
        builder.ToTable("assessments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.RunId).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.Property(x => x.VesselId).IsRequired();
        builder.Property(x => x.Language).IsRequired().HasMaxLength(8);
        builder.Property(x => x.ProblemTextRedacted).IsRequired();
        builder.Property(x => x.ClarificationQuestionsJson).HasColumnType("jsonb");
        builder.Property(x => x.ClarificationAnswersRedactedJson).HasColumnType("jsonb");
        builder.Property(x => x.OutputJson).IsRequired().HasColumnType("jsonb");
        builder.Property(x => x.ModelId).IsRequired().HasMaxLength(128);
        builder.Property(x => x.PromptId).HasMaxLength(128);
        builder.Property(x => x.SafetyLevel).IsRequired().HasConversion<int>();
        builder.Property(x => x.OriginalProposalJson).HasColumnType("jsonb");
        builder.Property(x => x.ProposalVersion).IsRequired();
        builder.Property(x => x.ServiceRequestId);
        builder.Property(x => x.LastActionError).HasMaxLength(100);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.OwnsOne(x => x.Proposal, proposal =>
        {
            proposal.Property(p => p.Title).IsRequired().HasMaxLength(AssessmentProposal.TitleMaxLength).HasColumnName("ProposalTitle");
            proposal.Property(p => p.Description).HasMaxLength(AssessmentProposal.DescriptionMaxLength).HasColumnName("ProposalDescription");
            proposal.Property(p => p.ServiceCategoryCode).IsRequired().HasMaxLength(64).HasColumnName("ProposalServiceCategoryCode");
            proposal.Property(p => p.Priority).IsRequired().HasConversion<int>().HasColumnName("ProposalPriority");
            proposal.Property(p => p.LocationCityCode).HasMaxLength(16).HasColumnName("ProposalLocationCityCode");
            proposal.Property(p => p.LocationMarinaName).HasMaxLength(200).HasColumnName("ProposalLocationMarinaName");
        });
        builder.Navigation(x => x.Proposal).IsRequired();

        builder.HasIndex(x => x.RunId).IsUnique();
        builder.HasIndex(x => new { x.OwnerUserId, x.CreatedAtUtc });
    }
}
