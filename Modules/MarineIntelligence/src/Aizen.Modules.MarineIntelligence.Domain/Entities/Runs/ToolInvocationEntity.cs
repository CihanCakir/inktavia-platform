using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

[DocumentationInfo("Tool invocation entity", "One tool call made by an agent step; persisted before the remote call is made.")]
[NoMessagebusSync]
public sealed class ToolInvocationEntity : AizenEntityWithAudit
{
    private ToolInvocationEntity() { }

    public long AgentStepId { get; private set; }
    public string ToolName { get; private set; } = string.Empty;
    public string ToolVersion { get; private set; } = string.Empty;
    public AgentActionLevel ActionLevel { get; private set; }
    public string ArgumentsHash { get; private set; } = string.Empty;
    public string? IdempotencyKey { get; private set; }
    /// <summary>The approval consumed by a side-effecting call; null for read and prepare calls.</summary>
    public long? ApprovalGrantId { get; private set; }
    public AgentExecutionStatus Status { get; private set; }
    public string? ResultCode { get; private set; }
    public DateTime StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    internal static ToolInvocationEntity Start(AgentToolCall call, long? approvalGrantId, DateTime utcNow) => new()
    {
        ToolName = call.ToolName,
        ToolVersion = call.ToolVersion,
        ActionLevel = call.ActionLevel,
        ArgumentsHash = call.ArgumentsHash,
        IdempotencyKey = call.IdempotencyKey,
        ApprovalGrantId = approvalGrantId,
        Status = AgentExecutionStatus.Started,
        StartedAt = utcNow,
        IsActive = true,
    };

    internal void Close(AgentExecutionStatus status, string? resultCode, DateTime utcNow)
    {
        Status = status;
        ResultCode = resultCode;
        // An unknown outcome is not complete: reconciliation closes it later.
        CompletedAt = status == AgentExecutionStatus.OutcomeUnknown ? null : utcNow;
    }
}
