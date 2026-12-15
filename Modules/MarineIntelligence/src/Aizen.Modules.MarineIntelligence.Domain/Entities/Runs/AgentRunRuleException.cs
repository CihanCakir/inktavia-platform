namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

/// <summary>Raised when an operation would break a run invariant. <see cref="Code"/> is stable and safe to map.</summary>
public sealed class AgentRunRuleException : InvalidOperationException
{
    public AgentRunRuleException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

public static class AgentRunRuleCodes
{
    public const string IllegalTransition = "agent_run.illegal_transition";
    public const string LeaseHeldByAnother = "agent_run.lease_held_by_another";
    public const string LeaseNotHeld = "agent_run.lease_not_held";
    public const string CancelRequested = "agent_run.cancel_requested";
    public const string StepAlreadyOpen = "agent_run.step_already_open";
    public const string NoOpenStep = "agent_run.no_open_step";
    public const string StepLimitReached = "agent_run.step_limit_reached";
    public const string ApprovalRequired = "agent_run.approval_required";
    public const string ApprovalExpired = "agent_run.approval_expired";
    public const string ApprovalNotExpired = "agent_run.approval_not_expired";
    public const string ActionLevelNotAllowed = "agent_run.action_level_not_allowed";
}
