using Aizen.Core.AI.Abstraction.Usage;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

public sealed class FakeAiInvocationRecorder : IAiInvocationRecorder
{
    public List<AiInvocationRecord> Records { get; } = new();

    public Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }
}
