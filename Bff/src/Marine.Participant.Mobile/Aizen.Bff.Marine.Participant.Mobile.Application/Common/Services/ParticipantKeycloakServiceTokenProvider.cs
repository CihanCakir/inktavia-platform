using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;

/// <summary>
/// Acquires and caches a Keycloak client_credentials (service account) token for the
/// marine-mobile-bff confidential client. Used for BFF → module calls (Authorization header)
/// and for Keycloak Admin API calls. Never logs the secret or the token.
/// </summary>
public interface IParticipantKeycloakServiceTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}

internal sealed class ParticipantKeycloakServiceTokenProvider : IParticipantKeycloakServiceTokenProvider
{
    private const string CacheKey = "marine-mobile-bff:keycloak-service-token";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    // Singleton service credential, never the participant's bearer token.
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private readonly MarineMobileKeycloakOptions _options;

    public ParticipantKeycloakServiceTokenProvider(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        IOptions<MarineMobileKeycloakOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CacheKey, out string? cached) && !string.IsNullOrEmpty(cached))
            return cached!;

        await _refresh.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(CacheKey, out cached) && !string.IsNullOrEmpty(cached))
                return cached;

            return await RefreshAsync(cancellationToken);
        }
        finally
        {
            _refresh.Release();
        }
    }

    private async Task<string> RefreshAsync(CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient("MarineMobileKeycloak");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = _options.AdminClientId,
            ["client_secret"] = _options.AdminClientSecret
        });

        using var response = await client.PostAsync(_options.TokenEndpoint, content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<KeycloakTokenResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Keycloak returned an empty token response.");

        if (string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
            throw new InvalidOperationException("Invalid Keycloak service token response.");

        if (token.ExpiresIn > 60)
            _cache.Set(CacheKey, token.AccessToken, TimeSpan.FromSeconds(token.ExpiresIn - 60));

        return token.AccessToken;
    }

    private sealed class KeycloakTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = default!;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }
}
