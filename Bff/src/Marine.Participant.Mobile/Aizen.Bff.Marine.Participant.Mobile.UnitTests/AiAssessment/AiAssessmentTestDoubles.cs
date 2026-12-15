using Aizen.Bff.Marine.Participant.Mobile.Application.AiAssessment;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.RemoteClients;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Aizen.Core.Cache.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.ReferenceData.Abstraction.Dto.Catalog;
using Aizen.Modules.ReferenceData.Abstraction.Dto.LookupItem;
using Aizen.Modules.ReferenceData.Abstraction.Dto.Location;
using Aizen.Modules.ReferenceData.Abstraction.Dto.Marina;
using Aizen.Modules.ReferenceData.Abstraction.Request.Catalog;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using System.Text.Json;
using Refit;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests.AiAssessment;

internal sealed class FakeReferenceDataRemoteCall : IReferenceDataRemoteCall
{
    public List<LookupItemDto>? LookupItems { get; set; }
    public Exception? ThrowOnGetLookupItems { get; set; }
    public int GetLookupItemsCallCount { get; private set; }

    public Task<AizenApiResponse<List<LookupItemDto>>> GetLookupItems(string groupCode, bool onlyActive = true)
    {
        GetLookupItemsCallCount++;
        if (ThrowOnGetLookupItems is not null) throw ThrowOnGetLookupItems;
        return Task.FromResult(new AizenApiResponse<List<LookupItemDto>>(AizenResponseHeader.Success(), LookupItems ?? new List<LookupItemDto>()));
    }

    public Task<AizenApiResponse<List<CityDto>>> GetCitiesByCountry(string countryCode, bool onlyActive = true) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<CountryDto>>> GetCountries(bool onlyActive = true) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<MarinaNearbyDto>>> GetNearbyMarinas(double lat, double lng, int limit = 10) => throw new NotImplementedException();
    public Task<AizenApiResponse<MarinaDto>> GetMarinaById(long id) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<VesselBrandDto>>> GetVesselBrands(string? search = null, bool onlyActive = true, int take = 20) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<VesselModelDto>>> GetVesselModels(long brandId, string? search = null, string? typeCode = null, bool onlyActive = true, int take = 20) => throw new NotImplementedException();
    public Task<AizenApiResponse<VesselModelDto>> GetVesselModelById(long id) => throw new NotImplementedException();
    public Task<AizenApiResponse<VesselBrandDto>> SubmitVesselBrand(SubmitVesselBrandRequest req) => throw new NotImplementedException();
    public Task<AizenApiResponse<VesselModelDto>> SubmitVesselModel(long brandId, SubmitVesselModelRequest req) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<EngineBrandDto>>> GetEngineBrands(string? search = null, bool onlyActive = true, int take = 20) => throw new NotImplementedException();
    public Task<AizenApiResponse<List<EngineModelDto>>> GetEngineModels(long brandId, string? search = null, string? typeCode = null, bool onlyActive = true, int take = 20) => throw new NotImplementedException();
    public Task<AizenApiResponse<EngineModelDto>> GetEngineModelById(long id) => throw new NotImplementedException();
    public Task<AizenApiResponse<EngineBrandDto>> SubmitEngineBrand(SubmitEngineBrandRequest req) => throw new NotImplementedException();
    public Task<AizenApiResponse<EngineModelDto>> SubmitEngineModel(long brandId, SubmitEngineModelRequest req) => throw new NotImplementedException();
}

internal sealed class FakeParticipantIdentityHolder : IParticipantIdentityHolder
{
    public bool Resolved { get; private set; }
    public long? UserId { get; private set; }
    public long? ProfileId { get; private set; }

    public FakeParticipantIdentityHolder(long? userId = null, long? profileId = null)
    {
        if (userId is not null) Set(userId, profileId);
    }

    public void Set(long? userId, long? profileId)
    {
        UserId = userId;
        ProfileId = profileId;
        Resolved = true;
    }
}

/// <summary>Builds the raw <c>Refit.ApiResponse&lt;T&gt;</c> shapes MI's owner controller actually returns —
/// success with a body, or a non-success status whose content is the module's own <c>{code,message}</c> JSON
/// (or no content at all, for the bodiless 404s).</summary>
internal static class MiApiResponseFactory
{
    public static ApiResponse<T> Success<T>(T content) =>
        new(new HttpResponseMessage(HttpStatusCode.OK), content, new RefitSettings());

    public static ApiResponse<T> Accepted<T>(T content) =>
        new(new HttpResponseMessage(HttpStatusCode.Accepted), content, new RefitSettings());

    public static async Task<ApiResponse<T>> NotFoundAsync<T>()
    {
        var response = new HttpResponseMessage(HttpStatusCode.NotFound);
        var error = await ApiException.Create(
            new HttpRequestMessage(HttpMethod.Get, "http://marine-intelligence-api/x"), HttpMethod.Get,
            response, new RefitSettings());
        return new ApiResponse<T>(response, default, new RefitSettings(), error);
    }

    public static async Task<ApiResponse<T>> ConflictAsync<T>(string code, string message)
    {
        var json = JsonSerializer.Serialize(new { code, message });
        var response = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        var error = await ApiException.Create(
            new HttpRequestMessage(HttpMethod.Post, "http://marine-intelligence-api/x"), HttpMethod.Post,
            response, new RefitSettings());
        return new ApiResponse<T>(response, default, new RefitSettings(), error);
    }
}

internal sealed class FakeMarineIntelligenceRemoteCall : IMarineIntelligenceRemoteCall
{
    public ApiResponse<MiRunRefDto>? StartResponse { get; set; }
    public ApiResponse<MiGetAssessmentResponseDto>? GetResponse { get; set; }
    public ApiResponse<MiRunRefDto>? AnswerResponse { get; set; }
    public ApiResponse<MiRunRefDto>? EditResponse { get; set; }
    public ApiResponse<MiRunRefDto>? ApproveResponse { get; set; }
    public ApiResponse<MiRunRefDto>? RejectResponse { get; set; }
    public ApiResponse<MiGetAiConsentResponseDto>? GetConsentResponse { get; set; }
    public ApiResponse<MiSetAiConsentResponseDto>? SetConsentResponse { get; set; }

    public int GetAssessmentCallCount { get; private set; }
    public MiStartAssessmentRemoteRequest? LastStartRequest { get; private set; }

    public Task<ApiResponse<MiRunRefDto>> StartAssessment(MiStartAssessmentRemoteRequest request)
    {
        LastStartRequest = request;
        return Task.FromResult(StartResponse!);
    }

    public Task<ApiResponse<MiGetAssessmentResponseDto>> GetAssessment(long runId)
    {
        GetAssessmentCallCount++;
        return Task.FromResult(GetResponse!);
    }

    public Task<ApiResponse<MiRunRefDto>> AnswerClarification(long runId, MiAnswerClarificationRemoteRequest request)
        => Task.FromResult(AnswerResponse!);

    public Task<ApiResponse<MiRunRefDto>> EditProposal(long runId, MiEditProposalRemoteRequest request)
        => Task.FromResult(EditResponse!);

    public Task<ApiResponse<MiRunRefDto>> ApproveProposal(long runId, MiApproveProposalRemoteRequest request)
        => Task.FromResult(ApproveResponse!);

    public Task<ApiResponse<MiRunRefDto>> RejectProposal(long runId) => Task.FromResult(RejectResponse!);

    public Task<ApiResponse<MiGetAiConsentResponseDto>> GetAiConsent() => Task.FromResult(GetConsentResponse!);

    public Task<ApiResponse<MiSetAiConsentResponseDto>> SetAiConsent(MiSetAiConsentRemoteRequest request)
        => Task.FromResult(SetConsentResponse!);
}

/// <summary>In-memory stand-in for the cache-backed rate limiter — lets tests assert the limiter's decisions
/// and observations without standing up Redis.</summary>
internal sealed class FakeMobileAiStartRateLimiter : IMobileAiStartRateLimiter
{
    private readonly HashSet<long> _active = new();

    public bool AllowStarts { get; set; } = true;
    public string? DenialCode { get; set; } = "assessment-rate-limited";
    public int RecordStartCallCount { get; private set; }
    public List<long> TerminalRunIds { get; } = new();

    public Task<MobileAiStartCheckResult> CheckAsync(long userId, CancellationToken ct) =>
        Task.FromResult(AllowStarts ? MobileAiStartCheckResult.Ok : new MobileAiStartCheckResult(false, DenialCode));

    public Task RecordStartAsync(long userId, long runId, CancellationToken ct)
    {
        RecordStartCallCount++;
        _active.Add(runId);
        return Task.CompletedTask;
    }

    public Task RecordTerminalAsync(long userId, long runId, CancellationToken ct)
    {
        TerminalRunIds.Add(runId);
        _active.Remove(runId);
        return Task.CompletedTask;
    }
}

internal sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T> where T : class
{
    public StaticOptionsMonitor(T value) => CurrentValue = value;
    public T CurrentValue { get; }
    public T Get(string? name) => CurrentValue;
    public IDisposable OnChange(Action<T, string> listener) => new NoOpDisposable();
    private sealed class NoOpDisposable : IDisposable { public void Dispose() { } }
}

internal sealed class FakeMobileAiCategoryNameResolver : IMobileAiCategoryNameResolver
{
    public string? FixedName { get; set; }

    public Task<string> ResolveAsync(string categoryCode, string? language, CancellationToken ct) =>
        Task.FromResult(FixedName ?? categoryCode);
}

/// <summary>Minimal in-memory <see cref="IAizenDistributedCache"/> for exercising the REAL
/// <c>MobileAiStartRateLimiter</c>/<c>MobileAiCategoryNameResolver</c> (internal, visible via
/// InternalsVisibleTo) against real key/TTL/fail-open behavior instead of a hand-rolled substitute for the
/// limiter itself. <see cref="ThrowOnAccess"/> simulates a Redis outage (decision 4: "allow and log").</summary>
internal sealed class FakeDistributedCache : IAizenDistributedCache
{
    private readonly Dictionary<string, object?> _store = new();

    public bool ThrowOnAccess { get; set; }

    public Task<T> GetNoHash<T>(string key, CancellationToken token = default)
    {
        if (ThrowOnAccess) throw new InvalidOperationException("cache unavailable");
        return Task.FromResult(_store.TryGetValue(key, out var v) ? (T)v! : default!);
    }

    public Task<bool> SetNoHash<T>(string key, T value, TimeSpan ttl, CancellationToken token = default)
    {
        if (ThrowOnAccess) throw new InvalidOperationException("cache unavailable");
        _store[key] = value;
        return Task.FromResult(true);
    }

    public Task<bool> ExistNoHash(string key, CancellationToken token = default) =>
        Task.FromResult(_store.ContainsKey(key));

    public Task<bool> RemoveNoHash(string key, CancellationToken token = default) =>
        Task.FromResult(_store.Remove(key));

    public Task<bool> RemoveReadCacheEntry(string key, CancellationToken token = default) =>
        throw new NotImplementedException();

    public Task<dynamic> GetDirectStringToDynamic(string key, CancellationToken token = default) =>
        throw new NotImplementedException();

    public Task<Aizen.Core.Cache.Abstraction.Common.AizenStringCacheItem<T>> GetNoHashWitTtl<T>(string key, CancellationToken token = default) =>
        throw new NotImplementedException();

    public Task<T> GetAsync<T>(CancellationToken token = default) => throw new NotImplementedException();
    public Task<T> GetAsync<T>(string key, CancellationToken token = default) => throw new NotImplementedException();
    public Task<(bool keyExists, T cacheItem)> TryGetAsync<T>(CancellationToken token = default) => throw new NotImplementedException();
    public Task<(bool keyExists, T cacheItem)> TryGetAsync<T>(string key, CancellationToken token = default) => throw new NotImplementedException();
    public Task SetAsync<T>(T cacheItem, Aizen.Core.Cache.Abstraction.Common.AizenCacheOptions? cacheOptions = null, CancellationToken token = default) => throw new NotImplementedException();
    public Task SetAsync<T>(T cacheItem, string key, Aizen.Core.Cache.Abstraction.Common.AizenCacheOptions? cacheOptions = null, CancellationToken token = default) => throw new NotImplementedException();
    public Task<bool> ExistsAsync<T>(CancellationToken token = default) => throw new NotImplementedException();
    public Task<bool> ExistsAsync<T>(string key, CancellationToken token = default) => throw new NotImplementedException();
    public Task RemoveAsync<T>(CancellationToken token = default) => throw new NotImplementedException();
    public Task RemoveAsync<T>(string key, CancellationToken token = default) => throw new NotImplementedException();
}
