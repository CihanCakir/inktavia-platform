using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Usage;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// Exercises exactly the composition Program.cs builds (AizenGatewayChatClient wrapping the provider client),
/// with a fake provider client and a fake recorder standing in for the Anthropic SDK and the Postgres ledger.
/// No network call is possible: FakeChatClient holds no HttpClient.
/// </summary>
public class GatewayWiringTests
{
    private static AizenGatewayChatClient BuildGateway(
        FakeChatClient inner, FakeAiInvocationRecorder recorder, BudgetOptions? budget = null,
        string provider = "anthropic", string modelId = "claude-haiku-5-5", ModelPrice? pricing = null)
    {
        var chatOptions = new ChatModelOptions { Provider = provider, ModelId = modelId, RedactInput = true };
        var aiOptions = new AizenAiOptions { Budget = budget ?? new BudgetOptions() };
        aiOptions.Pricing.Add(pricing ?? new ModelPrice
        {
            ModelId = modelId, InputPerMillionUsd = 0.10m, OutputPerMillionUsd = 0.50m,
            PricingVersion = "anthropic-2026-11-26",
        });
        var optionsWrapper = Options.Create(aiOptions);

        var redactor = new RegexSensitiveDataRedactor();
        var costs = new AiCostCalculator(optionsWrapper);
        var budgetGuard = new AiBudgetGuard(new InMemoryAiSpendStore(), TimeProvider.System, optionsWrapper);

        return new AizenGatewayChatClient(inner, chatOptions, redactor, recorder, costs, budgetGuard, TimeProvider.System);
    }

    [Fact]
    public async Task Call_RecordsExactlyOneInvocation_WithProviderModelTokensCostOutcome()
    {
        var inner = new FakeChatClient { ModelId = "claude-haiku-5-5", InputTokens = 20, OutputTokens = 5 };
        var recorder = new FakeAiInvocationRecorder();
        var gateway = BuildGateway(inner, recorder);

        var response = await gateway.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "Reply with OK.") });

        response.Should().NotBeNull();
        recorder.Records.Should().HaveCount(1);
        var record = recorder.Records[0];
        record.Provider.Should().Be("anthropic");
        record.ModelId.Should().Be("claude-haiku-5-5");
        record.InputTokens.Should().Be(20);
        record.OutputTokens.Should().Be(5);
        record.Outcome.Should().Be(AiInvocationOutcome.Succeeded);
        record.CostUsd.Should().NotBeNull();
    }

    [Fact]
    public async Task Call_RedactsSensitiveInput_BeforeItReachesTheProviderClient()
    {
        var inner = new FakeChatClient();
        var recorder = new FakeAiInvocationRecorder();
        var gateway = BuildGateway(inner, recorder);
        const string iban = "TR330006100519786457841326";
        const string email = "someone@example.com";

        await gateway.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, $"My IBAN is {iban} and my email is {email}.") });

        inner.ReceivedMessages.Should().HaveCount(1);
        var sentText = string.Concat(inner.ReceivedMessages[0].SelectMany(m => m.Contents.OfType<TextContent>().Select(t => t.Text)));
        sentText.Should().NotContain(iban);
        sentText.Should().NotContain(email);
    }

    [Fact]
    public async Task Call_ExceedingPerUserLimit_ThrowsBudgetExceeded_RecordsIt_MakesNoProviderCall()
    {
        var inner = new FakeChatClient();
        var recorder = new FakeAiInvocationRecorder();
        var budget = new BudgetOptions { PerUserDailyLimitUsd = 0.01m };
        var gateway = BuildGateway(inner, recorder, budget);

        var scope = new AiUsageScope(UserId: 7);
        var context = new AiCallContext(scope);

        // First call spends under the limit...
        inner.InputTokens = 1_000_000; // forces a cost well above the 0.01 USD limit at $0.10/MTok input
        var act1 = async () => await gateway.GetResponseAsync(
            new[] { new ChatMessage(ChatRole.User, "hi") }, context.ApplyTo(null));
        await act1(); // Succeeds; records enough spend to exceed the limit next time.

        inner.ReceivedMessages.Clear();
        recorder.Records.Clear();

        // ...the second call for the same user must be rejected before reaching the provider.
        var act2 = async () => await gateway.GetResponseAsync(
            new[] { new ChatMessage(ChatRole.User, "hi again") }, context.ApplyTo(null));

        await act2.Should().ThrowAsync<Aizen.Core.AI.Abstraction.Usage.AiBudgetExceededException>();
        inner.ReceivedMessages.Should().BeEmpty();
        recorder.Records.Should().ContainSingle(r => r.Outcome == AiInvocationOutcome.BudgetExceeded);
    }

    [Fact]
    public async Task Call_WithOllamaProvider_AndZeroPriceModel_RecordsCostZero_NotNull()
    {
        var inner = new FakeChatClient { ModelId = "qwen3:8b", InputTokens = 15, OutputTokens = 4 };
        var recorder = new FakeAiInvocationRecorder();
        var zeroPrice = new ModelPrice
        {
            ModelId = "qwen3:8b", InputPerMillionUsd = 0m, OutputPerMillionUsd = 0m, PricingVersion = "local",
        };
        var gateway = BuildGateway(inner, recorder, provider: "ollama", modelId: "qwen3:8b", pricing: zeroPrice);

        await gateway.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "Reply with OK.") });

        recorder.Records.Should().ContainSingle();
        var record = recorder.Records[0];
        record.Provider.Should().Be("ollama");
        record.ModelId.Should().Be("qwen3:8b");
        record.Outcome.Should().Be(AiInvocationOutcome.Succeeded);
        record.CostUsd.Should().Be(0m); // zero, not null: a price IS configured, it is just zero.
    }
}
