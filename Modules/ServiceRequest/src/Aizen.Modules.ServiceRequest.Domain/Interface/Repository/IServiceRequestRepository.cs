using Aizen.Core.Domain;
using Aizen.Modules.ServiceRequest.Abstraction.Request.Filter;
using Aizen.Modules.ServiceRequest.Abstraction.Response.Admin;
using Aizen.Modules.ServiceRequest.Abstraction.Response.Provider;
using Aizen.Modules.ServiceRequest.Domain.Entities.Pricing;
using Aizen.Modules.ServiceRequest.Domain.Entities.ServiceRequest;
using Aizen.Modules.ServiceRequest.Domain.ReadModel;

namespace Aizen.Modules.ServiceRequest.Domain.Interface.Repository;

[DocumentationInfo("Service request repository interface", "Data access contract for the ServiceRequest aggregate root.")]
public interface IServiceRequestRepository
{
    Task<ServiceRequestEntity?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<ServiceRequestEntity?> GetByIdWithDetailsAsync(long id, CancellationToken ct = default);
    Task<ServiceRequestEntity?> GetReadOnlyDetailAsync(long id, CancellationToken ct = default);
    Task<ServiceRequestEntity?> GetByCodeAsync(string requestCode, CancellationToken ct = default);

    /// <summary>marine-intelligence/05 decision 6 — idempotent replay lookup for the internal create endpoint.</summary>
    Task<ServiceRequestEntity?> GetByExternalIdempotencyKeyAsync(Guid idempotencyKey, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceRequestEntity>> GetByOwnerUserIdAsync(long ownerUserId, int skip, int take, CancellationToken ct = default);
    Task<int> CountByOwnerUserIdAsync(long ownerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceRequestEntity>> GetByVesselIdAsync(long vesselId, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceRequestEntity>> GetAdminListAsync(AdminServiceRequestFilterRequest filter, CancellationToken ct = default);
    Task<int> CountAdminAsync(AdminServiceRequestFilterRequest filter, CancellationToken ct = default);
    Task<GetAdminServiceRequestStatsResponse> GetAdminStatsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ServiceRequestStatusCount>> GetStatusBreakdownAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ServiceRequestEntity>> GetOpenForProviderAsync(long providerProfileId, ProviderAvailableServiceRequestFilterRequest filter, CancellationToken ct = default);
    Task<int> CountOpenForProviderAsync(long providerProfileId, ProviderAvailableServiceRequestFilterRequest filter, CancellationToken ct = default);
    Task<List<ProviderDiscoveryItemDto>> GetDiscoveryAsync(long providerProfileId, ProviderServiceRequestDiscoveryFilter filter, CancellationToken ct = default);
    Task<List<DiscoveryMarkerDto>> GetDiscoveryMarkersAsync(long providerProfileId, ProviderServiceRequestDiscoveryFilter filter, CancellationToken ct = default);
    Task<ProviderDiscoverySummaryResponse> GetDiscoverySummaryAsync(long providerProfileId, ProviderServiceRequestDiscoveryFilter filter, CancellationToken ct = default);
    Task AddAsync(ServiceRequestEntity entity, CancellationToken ct = default);
    void Update(ServiceRequestEntity entity);

    /// <summary>
    /// CargoDry supply flow — the OLDEST still-open (accepted, escrow held, not yet completed/closed/cancelled)
    /// CARGODRY_SUPPLY request for the owner+vessel+product, with its Offers loaded. Deterministic tie-break by
    /// CreateDate asc. Returns null for a walk-in activation (no matching SR) or a product/vessel mismatch.
    /// </summary>
    Task<ServiceRequestEntity?> GetOldestOpenCargoDrySupplyAsync(
        long ownerUserId, long vesselId, string productCode, CancellationToken ct = default);

    /// <summary>CargoDry supply v2 — ids of open supply orders whose provider-accept window has elapsed (cargo fallback due).</summary>
    Task<IReadOnlyList<long>> GetCargoDrySupplyAcceptTimedOutIdsAsync(DateTime nowUtc, int maxBatch, CancellationToken ct = default);

    /// <summary>CargoDry supply v2 — ids of supply orders due to auto-complete: delivered-and-overdue (Assigned) OR shipped-and-overdue (Shipped).</summary>
    Task<IReadOnlyList<long>> GetCargoDrySupplyAutoCompleteDueIdsAsync(DateTime nowUtc, int maxBatch, CancellationToken ct = default);

    /// <summary>CargoDry supply v2 — admin cargo-orders/history listing: paged CARGODRY_SUPPLY SRs. When
    /// <paramref name="statuses"/> is null/empty, every status is returned (full history); otherwise filtered to the set.
    /// Optional <paramref name="ownerUserId"/> narrows to one owner (the cargo "what did this owner buy" view).
    /// Includes the Assignment nav so callers can derive order path (provider-fulfilled vs cargo direct sale).</summary>
    Task<(IReadOnlyList<ServiceRequestEntity> Items, int Total)> GetCargoDrySupplyOrdersAsync(
        IReadOnlyList<Abstraction.Enum.ServiceRequestStatus>? statuses, long? ownerUserId, int skip, int take, CancellationToken ct = default);

    /// <summary>BE-S4 — travel-pricing details keyed by offer-item id, for the given offer items (Travel lines). Read-only.</summary>
    Task<IReadOnlyDictionary<long, TravelPricingDetailEntity>> GetTravelPricingByOfferItemIdsAsync(
        IReadOnlyCollection<long> offerItemIds, CancellationToken ct = default);

    /// <summary>
    /// Payment auto-release eligibility check — status + open-dispute flag for the given ids, in one query.
    /// Ids with no matching row are simply absent from the result (the caller treats them as not found).
    /// </summary>
    Task<IReadOnlyList<ServiceRequestReleaseEligibilityRow>> GetReleaseEligibilityAsync(
        IReadOnlyCollection<long> serviceRequestIds, CancellationToken ct = default);
}
