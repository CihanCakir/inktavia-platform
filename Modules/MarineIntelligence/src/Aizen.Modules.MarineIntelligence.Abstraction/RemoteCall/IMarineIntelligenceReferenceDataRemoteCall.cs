using Aizen.Core.Infrastructure.Api;
using Aizen.Core.RemoteCall.Abstraction;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;

namespace Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;

/// <summary>
/// marineintelligence-api → referencedata-api (marine-intelligence/04, decision 6): the ServiceCategoryCode
/// closed list is owned by ReferenceData's SERVICE_PROVIDER_CATEGORY lookup group, not a static MI list — so
/// this reads it instead of mirroring it in config. Reuses the existing R4 lookup-items-by-group read (same
/// endpoint ServiceRequest and Payment already call); the ReferenceData query is itself distributed-cached
/// (24 h) server-side. Token-less: the ReferenceData endpoint is a public, anonymous read.
/// </summary>
public interface IMarineIntelligenceReferenceDataRemoteCall : IAizenRemoteCall
{
    [AizenRemoteCallGet("/api/v1/reference-data/lookup-groups/lookup-items/{groupCode}?onlyActive={onlyActive}")]
    Task<AizenApiResponse<List<MiLookupItemDto>>> GetLookupItemsByGroupAsync(
        string groupCode, bool onlyActive, CancellationToken cancellationToken = default);
}
