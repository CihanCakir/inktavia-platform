using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Core.Cache.Abstraction;
using Microsoft.Extensions.Logging;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;

internal sealed class MobileAiCategoryNameResolver : IMobileAiCategoryNameResolver
{
    private const string GroupCode = "SERVICE_PROVIDER_CATEGORY";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(1);

    private readonly IReferenceDataRemoteCall _referenceData;
    private readonly IAizenDistributedCache _cache;
    private readonly ILogger<MobileAiCategoryNameResolver> _logger;

    public MobileAiCategoryNameResolver(
        IReferenceDataRemoteCall referenceData, IAizenDistributedCache cache,
        ILogger<MobileAiCategoryNameResolver> logger)
    {
        _referenceData = referenceData;
        _cache = cache;
        _logger = logger;
    }

    public async Task<string> ResolveAsync(string categoryCode, string? language, CancellationToken ct)
    {
        var isTr = string.Equals(language, "tr", StringComparison.OrdinalIgnoreCase);
        var cacheKey = $"mi-category-name:{(isTr ? "tr" : "default")}:{categoryCode}";

        try
        {
            var cached = await _cache.GetNoHash<string>(cacheKey, ct);
            if (!string.IsNullOrWhiteSpace(cached)) return cached;

            var response = await _referenceData.GetLookupItems(GroupCode);
            var item = response?.Body?.FirstOrDefault(i =>
                string.Equals(i.Code, categoryCode, StringComparison.OrdinalIgnoreCase));
            if (item is null) return categoryCode;

            var name = isTr ? (item.DisplayNameTr ?? item.Name) : item.Name;
            await _cache.SetNoHash(cacheKey, name, CacheTtl, ct);
            return name;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Resolving category display name for {CategoryCode} failed; using the code.", categoryCode);
            return categoryCode;
        }
    }
}
