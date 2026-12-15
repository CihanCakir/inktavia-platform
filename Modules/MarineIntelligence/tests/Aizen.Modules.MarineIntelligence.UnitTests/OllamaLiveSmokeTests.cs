using System.Diagnostics;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Providers.Ollama;
using Aizen.Core.AI.Usage;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace Aizen.Modules.MarineIntelligence.UnitTests;

/// <summary>
/// Makes real calls to a local Ollama server (TR/EN/AR "reply OK" prompts), through the core-ai/02 provider
/// registry's <see cref="OllamaChatProvider"/> (not a direct OllamaSharp construction) wrapped by the same
/// gateway Program.cs builds. Skipped by default: this needs Ollama installed and the model pulled. To run it
/// locally: set AIZEN_AI_LIVE_OLLAMA=1 (optionally AizenAI__Providers__Ollama__Endpoint /
/// AizenAI__Gateway__Chat__ModelId to override the Development defaults), then run this test class specifically.
///
/// Does not assert the exact reply word: a correct answer can be "Tamam", "حسنًا", "Okay", etc. — only that the
/// model actually answered, with no leaked "thinking" text and within the configured gateway timeout.
/// </summary>
public class OllamaLiveSmokeTests
{
    private readonly ITestOutputHelper _output;

    public OllamaLiveSmokeTests(ITestOutputHelper output) => _output = output;

    [SkippableFact]
    public async Task Smoke_RealOllamaCall_RepliesOk_InThreeLanguages()
    {
        var liveEnabled = Environment.GetEnvironmentVariable("AIZEN_AI_LIVE_OLLAMA") == "1";
        Skip.IfNot(liveEnabled,
            "Set AIZEN_AI_LIVE_OLLAMA=1 to run this against a local Ollama server. Requires Ollama installed and " +
            "`ollama pull qwen3:8b` (or override AizenAI__Gateway__Chat__ModelId). Skipped by default: no network " +
            "call, no Ollama install here.");

        var endpoint = Environment.GetEnvironmentVariable("AizenAI__Providers__Ollama__Endpoint") ?? "http://localhost:11434";
        var modelId = Environment.GetEnvironmentVariable("AizenAI__Gateway__Chat__ModelId") ?? "qwen3:8b";

        var providerConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Endpoint"] = endpoint,
        }).Build();
        var services = new ServiceCollection().BuildServiceProvider();
        var providerClient = new OllamaChatProvider().Create(
            new AizenChatProviderContext(modelId, providerConfiguration, services));

        var chatOptions = new ChatModelOptions { Provider = "ollama", ModelId = modelId, Timeout = TimeSpan.FromSeconds(120) };
        var aiOptions = new AizenAiOptions();
        aiOptions.Pricing.Add(new ModelPrice { ModelId = modelId, InputPerMillionUsd = 0m, OutputPerMillionUsd = 0m, PricingVersion = "local" });
        var optionsWrapper = Options.Create(aiOptions);

        var gateway = new AizenGatewayChatClient(
            providerClient,
            chatOptions,
            new RegexSensitiveDataRedactor(),
            new LoggingAiInvocationRecorder(NullLogger<LoggingAiInvocationRecorder>.Instance),
            new AiCostCalculator(optionsWrapper),
            new AiBudgetGuard(new InMemoryAiSpendStore(), TimeProvider.System, optionsWrapper),
            TimeProvider.System);

        foreach (var language in new[] { "Turkish", "English", "Arabic" })
        {
            var watch = Stopwatch.StartNew();
            var response = await gateway.GetResponseAsync(
                new[] { new ChatMessage(ChatRole.User, $"Reply with the single word OK in {language}.") });
            watch.Stop();

            _output.WriteLine($"{language}: \"{response.Text}\" ({watch.ElapsedMilliseconds} ms, " +
                $"in={response.Usage?.InputTokenCount}, out={response.Usage?.OutputTokenCount})");

            response.Text.Should().NotBeNullOrWhiteSpace();
            response.Text.Should().NotContainEquivalentOf("<think");
            response.Text.Should().NotContainEquivalentOf("</think");
            response.Usage.Should().NotBeNull();
            response.Usage!.InputTokenCount.Should().NotBeNull().And.BeGreaterThan(0);
            response.Usage.OutputTokenCount.Should().NotBeNull().And.BeGreaterThan(0);
            watch.Elapsed.Should().BeLessThanOrEqualTo(chatOptions.Timeout);
        }
    }
}
