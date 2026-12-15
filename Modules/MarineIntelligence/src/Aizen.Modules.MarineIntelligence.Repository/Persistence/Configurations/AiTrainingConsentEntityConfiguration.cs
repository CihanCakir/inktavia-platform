using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence.Configurations;

public sealed class AiTrainingConsentEntityConfiguration : IEntityTypeConfiguration<AiTrainingConsentEntity>
{
    public void Configure(EntityTypeBuilder<AiTrainingConsentEntity> builder)
    {
        builder.ToTable("ai_training_consents");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.ConsentTextVersion).HasMaxLength(64);

        builder.HasIndex(x => x.UserId).IsUnique();
    }
}
