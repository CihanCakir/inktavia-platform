using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Tools;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

public sealed class FakeAgentTool : IAgentTool
{
    public required string Name { get; init; }
    public string Version { get; init; } = "1";
    public AgentActionLevel Level { get; init; } = AgentActionLevel.Read;
    public required Type ArgumentsType { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    public Func<ToolExecutionContext, object, CancellationToken, Task<ToolOutcome>>? OnExecute { get; set; }
    public int ExecuteCallCount { get; private set; }

    public async Task<ToolOutcome> ExecuteAsync(ToolExecutionContext context, object arguments, CancellationToken ct)
    {
        ExecuteCallCount++;
        if (OnExecute is not null) return await OnExecute(context, arguments, ct);
        return new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.Ok, null);
    }
}
