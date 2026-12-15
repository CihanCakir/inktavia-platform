using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Settings;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Gateway;
using Aizen.Core.AI.Privacy;
using Aizen.Core.AI.Usage;
using FluentAssertions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.UnitTests;

/// <summary>
/// Gateway wiring kept in MI (core-ai/02 moved provider *selection* to Core/AI; this is a ledger/wiring
/// behaviour): calling the gateway with the "none" provider's <see cref="NotConfiguredChatClient"/> records
/// exactly one failed, cost-null ledger row instead of silently doing nothing or making a network call.
/// </summary>
public class NoneProviderGatewayTests
{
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
    public async Task Call_WithNoneProvider_ThrowsAiProviderNotConfigured_RecordsOneFailedRow_NoCost()
    {
        var recorder = new CapturingRecorder();
        var gateway = new AizenGatewayChatClient(
            new NotConfiguredChatClient(),
            new ChatModelOptions { Provider = "none", ModelId = "none" },
            new RegexSensitiveDataRedactor(),
            recorder,
            new AiCostCalculator(Options.Create(new AizenAiOptions())),
            new AiBudgetGuard(new InMemoryAiSpendStore(), TimeProvider.System, Options.Create(new AizenAiOptions())),
            TimeProvider.System);

        var act = async () => await gateway.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, "hi") });

        await act.Should().ThrowAsync<AiProviderNotConfiguredException>();
        recorder.Records.Should().ContainSingle();
        var record = recorder.Records[0];
        record.Outcome.Should().Be(AiInvocationOutcome.Failed);
        record.ErrorCode.Should().Be(nameof(AiProviderNotConfiguredException));
        record.CostUsd.Should().BeNull();
    }
}
