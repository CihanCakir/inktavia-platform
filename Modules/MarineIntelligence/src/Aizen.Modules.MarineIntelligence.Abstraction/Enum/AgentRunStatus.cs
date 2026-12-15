namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>Lifecycle state of an agent run. Allowed transitions are enforced by the run aggregate.</summary>
public enum AgentRunStatus
{
    Created = 1,
    Running = 2,
    AwaitingUserInput = 3,
    AwaitingApproval = 4,
    /// <summary>An approved, side-effecting action is in flight.</summary>
    Executing = 5,
    /// <summary>A side-effecting action was started but its result is not known yet; it must be reconciled.</summary>
    OutcomeUnknown = 6,
    /// <summary>Reconciliation could not determine the result; a person has to look at it. Final for the agent.</summary>
    NeedsAttention = 7,
    Succeeded = 8,
    Failed = 9,
    Cancelled = 10,
    Expired = 11,
}
