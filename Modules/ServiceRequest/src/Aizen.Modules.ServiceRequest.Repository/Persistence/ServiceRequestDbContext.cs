using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Aizen.Core.EFCore;
using Aizen.Modules.ServiceRequest.Domain.Entities.Assignment;
using Aizen.Modules.ServiceRequest.Domain.Entities.ChangeOrder;
using Aizen.Modules.ServiceRequest.Domain.Entities.Completion;
using Aizen.Modules.ServiceRequest.Domain.Entities.Conversation;
using Aizen.Modules.ServiceRequest.Domain.Entities.Dispute;
using Aizen.Modules.ServiceRequest.Domain.Entities.Maintenance;
using Aizen.Modules.ServiceRequest.Domain.Entities.Offer;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.Entities.WorkLog;
using Aizen.Modules.ServiceRequest.Domain.Entities.Catalog;
using Aizen.Modules.ServiceRequest.Domain.Entities.Pricing;
using Aizen.Modules.ServiceRequest.Domain.Entities.WorkPhase;
using Microsoft.EntityFrameworkCore;

[assembly: InternalsVisibleTo("Aizen.Modules.ServiceRequest.Application.UnitTests")]

namespace Aizen.Modules.ServiceRequest.Repository.Persistence;

[DocumentationInfo("ServiceRequest EF DbContext", "EF Core context for the service request PostgreSQL schema.")]
public sealed class ServiceRequestDbContext : AizenDbContext
{
    public ServiceRequestDbContext(DbContextOptions<ServiceRequestDbContext> options)
        : base(options) { }

    public DbSet<ServiceRequestEntity> ServiceRequests => Set<ServiceRequestEntity>();
    public DbSet<ServiceRequestItemEntity> ServiceRequestItems => Set<ServiceRequestItemEntity>();
    public DbSet<ServiceRequestStatusHistoryEntity> ServiceRequestStatusHistories => Set<ServiceRequestStatusHistoryEntity>();
    public DbSet<ServiceRequestAttachmentEntity> ServiceRequestAttachments => Set<ServiceRequestAttachmentEntity>();
    public DbSet<ServiceRequestMessageEntity> ServiceRequestMessages => Set<ServiceRequestMessageEntity>();
    public DbSet<ServiceRequestOfferEntity> ServiceRequestOffers => Set<ServiceRequestOfferEntity>();
    public DbSet<ServiceRequestOfferItemEntity> ServiceRequestOfferItems => Set<ServiceRequestOfferItemEntity>();
    public DbSet<OfferFxSnapshotEntity> OfferFxSnapshots => Set<OfferFxSnapshotEntity>();   // BE-S3b
    public DbSet<ServiceChangeOrderEntity> ServiceChangeOrders => Set<ServiceChangeOrderEntity>();   // BE-S11b
    public DbSet<ServiceChangeOrderItemEntity> ServiceChangeOrderItems => Set<ServiceChangeOrderItemEntity>();   // BE-S11b
    public DbSet<ServiceRequestAssignmentEntity> ServiceRequestAssignments => Set<ServiceRequestAssignmentEntity>();
    public DbSet<Domain.Entities.Trip.ServiceRequestTripEntity> ServiceRequestTrips => Set<Domain.Entities.Trip.ServiceRequestTripEntity>();   // Phase-2 live trip tracking
    public DbSet<Domain.Entities.Trip.ServiceRequestTripPositionEntity> TripPositions => Set<Domain.Entities.Trip.ServiceRequestTripPositionEntity>();
    public DbSet<ServiceRequestWorkLogEntity> ServiceRequestWorkLogs => Set<ServiceRequestWorkLogEntity>();
    public DbSet<ServiceRequestCompletionEntity> ServiceRequestCompletions => Set<ServiceRequestCompletionEntity>();
    public DbSet<ServiceRequestDisputeEntity> ServiceRequestDisputes => Set<ServiceRequestDisputeEntity>();
    public DbSet<MaintenanceScheduleEntity> MaintenanceSchedules => Set<MaintenanceScheduleEntity>();   // S12
    public DbSet<WorkPhaseEntity> WorkPhases => Set<WorkPhaseEntity>();
    public DbSet<ServiceRequestConversationEntity> Conversations => Set<ServiceRequestConversationEntity>();
    public DbSet<ConversationMessageEntity> ConversationMessages => Set<ConversationMessageEntity>();
    public DbSet<MessageAttachmentEntity> MessageAttachments => Set<MessageAttachmentEntity>();
    public DbSet<ProviderCatalogItemEntity> ProviderCatalogItems => Set<ProviderCatalogItemEntity>();
    public DbSet<ProviderOfferTemplateEntity> ProviderOfferTemplates => Set<ProviderOfferTemplateEntity>();
    public DbSet<ProviderOfferTemplateItemEntity> ProviderOfferTemplateItems => Set<ProviderOfferTemplateItemEntity>();

    // ── Pricing attributes (BE-S2, §20.6) — descriptive metadata, not part of the line money math ──
    public DbSet<PricingAttributeDefinitionEntity> PricingAttributeDefinitions => Set<PricingAttributeDefinitionEntity>();
    public DbSet<PricingAttributeDefinitionCategoryEntity> PricingAttributeDefinitionCategories => Set<PricingAttributeDefinitionCategoryEntity>();
    public DbSet<PricingAttributeValueEntity> PricingAttributeValues => Set<PricingAttributeValueEntity>();

    // ── Travel pricing detail (BE-S4a, §20.8) — descriptive derivation on the Travel line, not part of the line money math ──
    public DbSet<TravelPricingDetailEntity> TravelPricingDetails => Set<TravelPricingDetailEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("servicerequest");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ServiceRequestDbContext).Assembly);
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

    // Cache immutable property metadata per EF type, never DbContext, entries or entity values.
    private static readonly ConditionalWeakTable<IEntityType, IProperty[]> DateProperties = new();

    private void NormalizeDateTimeProperties()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;
            // Avoid allocating a PropertyEntry and boxing the value of every scalar on each save.
            var fields = DateProperties.GetValue(entry.Metadata, static type => type.GetProperties()
                .Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?))
                .ToArray());
            foreach (var field in fields)
            {
                var property = entry.Property(field);
                if (property.CurrentValue is DateTime dt && dt.Kind == DateTimeKind.Local)
                    SetUtc(property, dt.ToUniversalTime());
            }
        }
    }

    internal static void SetUtc(PropertyEntry property, DateTime utc)
    {
        property.CurrentValue = utc;
        // EF compares ticks only. On UTC hosts the CLR setter can be skipped for
        // a Kind-only correction. No persisted ticks changed in that case.
        if (property.CurrentValue is DateTime { Kind: DateTimeKind.Local } current
            && current.Ticks == utc.Ticks && !property.Metadata.IsIndexerProperty()
            && property.Metadata.PropertyInfo is { CanWrite: true } member)
            member.SetValue(property.EntityEntry.Entity, utc);
    }
}
