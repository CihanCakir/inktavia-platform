using Aizen.Core.EFCore;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Usage;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Repository.Persistence;

[DocumentationInfo("MarineIntelligence EF DbContext", "EF Core context for the marineintelligence PostgreSQL schema.")]
public sealed class MarineIntelligenceDbContext : AizenDbContext
{
    /// <summary>Schema of the module's tables and of its own EF migration history table.</summary>
    public const string SchemaName = "marineintelligence";

    public MarineIntelligenceDbContext(DbContextOptions<MarineIntelligenceDbContext> options)
        : base(options)
    {
    }

    public DbSet<AgentRunEntity> AgentRuns => Set<AgentRunEntity>();
    public DbSet<AgentStepEntity> AgentSteps => Set<AgentStepEntity>();
    public DbSet<ToolInvocationEntity> ToolInvocations => Set<ToolInvocationEntity>();
    public DbSet<AiInvocationEntity> AiInvocations => Set<AiInvocationEntity>();
    public DbSet<AgentRunInputEntity> AgentRunInputs => Set<AgentRunInputEntity>();
    public DbSet<AssessmentEntity> Assessments => Set<AssessmentEntity>();
    public DbSet<AssessmentExampleEntity> AssessmentExamples => Set<AssessmentExampleEntity>();
    public DbSet<AiTrainingConsentEntity> AiTrainingConsents => Set<AiTrainingConsentEntity>();
    public DbSet<ApprovalGrantEntity> ApprovalGrants => Set<ApprovalGrantEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MarineIntelligenceDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        NormalizeDateTimeProperties();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        NormalizeDateTimeProperties();
        return base.SaveChanges();
    }

    private void NormalizeDateTimeProperties()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;

            foreach (var property in entry.Properties)
            {
                if (property.CurrentValue is DateTime dt && dt.Kind == DateTimeKind.Local)
                    property.CurrentValue = dt.ToUniversalTime();
            }
        }
    }
}
