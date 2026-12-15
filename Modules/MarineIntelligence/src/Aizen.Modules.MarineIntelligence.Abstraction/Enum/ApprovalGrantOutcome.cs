namespace Aizen.Modules.MarineIntelligence.Abstraction.Enum;

/// <summary>
/// The real-world result of a <see cref="ApprovalGrantStatus.Consumed"/> grant's approved action, set once the
/// SR create call settles (immediately, or later by reconciliation). Null while the action's outcome is still
/// unresolved (<c>AgentRunStatus.OutcomeUnknown</c>). A <see cref="Failed"/> grant does not lock the proposal —
/// <see cref="Succeeded"/> or still-unresolved (null) does.
/// </summary>
public enum ApprovalGrantOutcome
{
    Succeeded = 1,
    Failed = 2
}
