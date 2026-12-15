using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

public interface IServiceCategoryCatalog
{
    /// <summary>Case-insensitive set of currently-active ServiceCategoryCode values, minus
    /// <c>MarineIntelligence:Assessment:ExcludedCategories</c> (mi/05 decision 5 — no money through the agent,
    /// e.g. <c>CARGODRY_SUPPLY</c>). A code outside this set is invalid output (mi/04 decision 6).</summary>
    Task<IReadOnlySet<string>> GetValidCodesAsync(CancellationToken ct);
}

/// <summary>
/// Cached read of the ServiceCategoryCode closed list (decision 6): the taxonomy is owned by ReferenceData's
/// SERVICE_PROVIDER_CATEGORY lookup group (dynamic, not a static MI list), so this wraps the RemoteCall with a
/// short in-process TTL cache — ReferenceData's own query is already distributed-cached (24 h) server-side, this
/// just avoids a remote hop on every assessment step. Excluded categories (mi/05 decision 5) are removed here so
/// neither the prompt nor the validator ever offers or accepts them — this is the "removed from the catalog"
/// half of decision 5's defence in depth; the SR internal endpoint independently rejects them too.
/// </summary>
public sealed class ServiceCategoryCatalog : IServiceCategoryCatalog
{
    private const string GroupCode = "SERVICE_PROVIDER_CATEGORY";
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(1);

    private readonly IMarineIntelligenceReferenceDataRemoteCall _remoteCall;
    private readonly IOptionsMonitor<AssessmentOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private IReadOnlySet<string>? _cached;
    private DateTimeOffset _cachedAtUtc;

    public ServiceCategoryCatalog(
        IMarineIntelligenceReferenceDataRemoteCall remoteCall, IOptionsMonitor<AssessmentOptions> options,
        TimeProvider timeProvider)
    {
        _remoteCall = remoteCall;
        _options = options;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlySet<string>> GetValidCodesAsync(CancellationToken ct)
    {
        if (TryGetFresh(out var fresh)) return fresh;

        await _lock.WaitAsync(ct);
        try
        {
            if (TryGetFresh(out fresh)) return fresh;

            var response = await _remoteCall.GetLookupItemsByGroupAsync(GroupCode, onlyActive: true, ct);
            var excluded = _options.CurrentValue.ExcludedCategories;
            var codes = (response.Body ?? new List<Abstraction.RemoteCall.Responses.MiLookupItemDto>())
                .Select(x => x.Code)
                .Where(code => !excluded.Contains(code, StringComparer.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _cached = codes;
            _cachedAtUtc = _timeProvider.GetUtcNow();
            return codes;
        }
        finally
        {
            _lock.Release();
        }
    }

    private bool TryGetFresh(out IReadOnlySet<string> codes)
    {
        if (_cached is not null && _timeProvider.GetUtcNow() - _cachedAtUtc < Ttl)
        {
            codes = _cached;
            return true;
        }
        codes = ImmutableEmpty;
        return false;
    }

    private static readonly IReadOnlySet<string> ImmutableEmpty = new HashSet<string>();
}
