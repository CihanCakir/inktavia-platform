using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

[DocumentationInfo("Agent step entity", "One ordered unit of work inside an agent run.")]
[NoMessagebusSync]
public sealed class AgentStepEntity : AizenEntityWithAudit
{
    private AgentStepEntity() { }

    public long AgentRunId { get; private set; }
    /// <summary>1-based order inside the run.</summary>
    public int Sequence { get; private set; }
    public AgentStepKind Kind { get; private set; }
    public AgentExecutionStatus Status { get; private set; }
    public string? ResultCode { get; private set; }
    public DateTime StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public ToolInvocationEntity? ToolInvocation { get; private set; }

    /// <summary>A step is open while its result is still outstanding.</summary>
    public bool IsOpen => Status is AgentExecutionStatus.Started or AgentExecutionStatus.OutcomeUnknown;

    internal static AgentStepEntity Start(
        int sequence, AgentStepKind kind, ToolInvocationEntity? invocation, DateTime utcNow) => new()
    {
        Sequence = sequence,
        Kind = kind,
        Status = AgentExecutionStatus.Started,
        StartedAt = utcNow,
        ToolInvocation = invocation,
        IsActive = true,
    };

    internal void Close(AgentExecutionStatus status, string? resultCode, DateTime utcNow)
    {
        Status = status;
        ResultCode = resultCode;
        CompletedAt = status == AgentExecutionStatus.OutcomeUnknown ? null : utcNow;
        ToolInvocation?.Close(status, resultCode, utcNow);
    }
}
