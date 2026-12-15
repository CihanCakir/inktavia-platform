using System.Diagnostics;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Usage;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace Aizen.Core.AI.Gateway.UnitTests;

/// <summary>
/// Proves the Ollama provider's own HttpClient (infinite Timeout, so it never competes with
/// AizenGatewayChatClient's own CancelAfter(_options.Timeout)) actually lets the gateway's timeout be what ends a
/// hung call (core-ai/02: moved from the MarineIntelligence host, same behaviour against the new provider
/// package). No real Ollama server: a fake HttpMessageHandler that never answers stands in for a hung one, and
/// the gateway's own short timeout must be what ends the call — not HttpClient's default, which would otherwise
/// take 100 s before this test could even observe it.
/// </summary>
public class OllamaTimeoutTests
{
    private sealed class NeverRespondingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable: the delay above only ever completes by cancellation");
        }
    }

    private sealed class CapturingRecorder : IAiInvocationRecorder
    {
        public readonly List<AiInvocationRecord> Records = new();
        public Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken)
        {
            Records.Add(record);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Call_WithHungServer_EndsAtGatewayTimeout_NotHttpClientDefault()
    {
        // Mirrors exactly what OllamaChatProvider.Create constructs: BaseAddress = endpoint, Timeout = Infinite,
        // so the gateway's own CancelAfter is the only thing that can ever cancel the call.
        var httpClient = new HttpClient(new NeverRespondingHandler())
        {
            BaseAddress = new Uri("http://localhost:11434"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
        IChatClient inner = new OllamaApiClient(httpClient, "qwen3:8b");

        var recorder = new CapturingRecorder();
        var chatOptions = new ChatModelOptions { Provider = "ollama", ModelId = "qwen3:8b", Timeout = TimeSpan.FromMilliseconds(300) };
        var optionsWrapper = Options.Create(new AizenAiOptions());
        var gateway = new AizenGatewayChatClient(
            inner, chatOptions, new RegexSensitiveDataRedactor(), recorder,
            new AiCostCalculator(optionsWrapper),
            new AiBudgetGuard(new InMemoryAiSpendStore(), TimeProvider.System, optionsWrapper),
            TimeProvider.System);

        var watch = Stopwatch.StartNew();
        var act = async () => await gateway.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "hi") });

        await act.Should().ThrowAsync<TimeoutException>();
        watch.Stop();

        // Nowhere near HttpClient's 100 s default: if that fired instead, this assertion alone would fail the
        // test after 100 s instead of ~300 ms, and the outcome below would be "Cancelled", not "TimedOut".
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        recorder.Records.Should().ContainSingle();
        recorder.Records[0].Outcome.Should().Be(AiInvocationOutcome.TimedOut);
    }
}
