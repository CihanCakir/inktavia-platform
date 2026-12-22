using System.Net;
using System.Net.Http.Json;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Options;
using Aizen.Bff.Marine.Participant.Mobile.Application.Common.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aizen.Bff.Marine.Participant.Mobile.UnitTests;

public sealed class ServiceTokenConcurrencyTests
{
    private sealed class Endpoint : HttpMessageHandler, IHttpClientFactory
    {
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public bool FailFirst;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var n = Interlocked.Increment(ref Calls);
            await Release.Task.WaitAsync(ct);
            if (FailFirst && n == 1) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { access_token = "synthetic", expires_in = 300 })
            };
        }
    }

    private static ParticipantKeycloakServiceTokenProvider Create(Endpoint endpoint, IMemoryCache cache)
        => new(endpoint, cache, Options.Create(new MarineMobileKeycloakOptions
        {
            BaseUrl = "https://example.invalid", Realm = "test", AdminClientId = "test", AdminClientSecret = "test"
        }));

    [Fact]
    public async Task Concurrent_cold_calls_share_one_service_token_even_when_a_waiter_cancels()
    {
        using var endpoint = new Endpoint();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var sut = Create(endpoint, cache);
        var requests = Enumerable.Range(0, 50).Select(_ => sut.GetAccessTokenAsync()).ToArray();
        using var cancellation = new CancellationTokenSource();
        var waiting = sut.GetAccessTokenAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        endpoint.Release.SetResult();
        var results = await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.All(results, token => Assert.Equal("synthetic", token));
        Assert.Equal(1, endpoint.Calls);
    }

    [Fact]
    public async Task Failed_refresh_allows_the_next_request_to_retry()
    {
        using var endpoint = new Endpoint { FailFirst = true };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var sut = Create(endpoint, cache);
        endpoint.Release.SetResult();
        await Assert.ThrowsAsync<HttpRequestException>(() => sut.GetAccessTokenAsync());
        Assert.Equal("synthetic", await sut.GetAccessTokenAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(2, endpoint.Calls);
    }
}
