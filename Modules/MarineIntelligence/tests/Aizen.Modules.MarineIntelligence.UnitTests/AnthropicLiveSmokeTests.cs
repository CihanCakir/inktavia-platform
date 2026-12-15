using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Providers.Anthropic;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.MarineIntelligence.UnitTests;

/// <summary>
/// Makes one real, paid call to the Anthropic API, through the core-ai/02 provider registry's
/// <see cref="AnthropicChatProvider"/> (not a raw SDK call) — the same construction path Program.cs uses. Skipped
/// by default — do not remove the guard. To run it locally: set AIZEN_AI_LIVE_ANTHROPIC=1 and
/// AizenAI__Providers__Anthropic__ApiKey (a real key, never committed), then run this test class specifically.
/// </summary>
public class AnthropicLiveSmokeTests
{
    [SkippableFact]
    public async Task Smoke_RealAnthropicCall_RepliesOk()
    {
        var liveEnabled = Environment.GetEnvironmentVariable("AIZEN_AI_LIVE_ANTHROPIC") == "1";
        var apiKey = Environment.GetEnvironmentVariable("AizenAI__Providers__Anthropic__ApiKey");

        Skip.IfNot(liveEnabled && !string.IsNullOrWhiteSpace(apiKey),
            "Set AIZEN_AI_LIVE_ANTHROPIC=1 and AizenAI__Providers__Anthropic__ApiKey (a real key) to run this " +
            "against the real Anthropic API. Skipped by default: this test costs real money.");

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiKey"] = apiKey,
        }).Build();
        var services = new ServiceCollection().BuildServiceProvider();
        var context = new AizenChatProviderContext("claude-haiku-5-5", configuration, services);
        var client = new AnthropicChatProvider().Create(context);

        var response = await client.GetResponseAsync(
            new[] { new ChatMessage(ChatRole.User, "Reply with the single word OK in English.") });

        response.Text.Should().Contain("OK");
    }
}
