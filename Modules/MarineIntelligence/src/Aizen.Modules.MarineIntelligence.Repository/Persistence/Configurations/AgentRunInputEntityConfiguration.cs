using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AgentRunInputEntityConfiguration : IEntityTypeConfiguration<AgentRunInputEntity>
{
    public void Configure(EntityTypeBuilder<AgentRunInputEntity> builder)
    {
        builder.ToTable("agent_run_inputs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Language).IsRequired().HasMaxLength(AgentRunInputEntity.LanguageMaxLength);
        builder.Property(x => x.ProblemTextRedacted).IsRequired();
        builder.Property(x => x.ClarificationQuestionsJson).HasColumnType("jsonb");
        builder.Property(x => x.ClarificationAnswersRedactedJson).HasColumnType("jsonb");

        builder.HasIndex(x => x.AgentRunId).IsUnique();
    }
}
