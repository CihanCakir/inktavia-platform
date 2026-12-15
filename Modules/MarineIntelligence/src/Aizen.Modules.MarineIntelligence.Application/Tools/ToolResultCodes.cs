namespace Aizen.Modules.MarineIntelligence.Application.Tools;

/// <summary>
/// Gateway- and tool-level result codes (marine-intelligence/03). Deliberately separate from
/// <c>AgentRunRuleCodes</c> (the <c>agent_run.*</c> domain-rule codes raised by <c>AgentRunEntity</c> itself) —
/// these are the Tool Gateway's own vocabulary, returned to the agent loop and recorded as
/// <c>ToolInvocationEntity.ResultCode</c>.
/// </summary>
public static class ToolResultCodes
{
    public const string Ok = "ok";
    public const string NotFound = "not-found";
    public const string ToolNotAllowed = "tool-not-allowed";
    public const string ApprovalRequired = "approval-required";
    public const string FinancialForbidden = "financial-forbidden";
    public const string InvalidArguments = "invalid-arguments";
    public const string ScopeMismatch = "scope-mismatch";
    public const string ToolTimeout = "tool-timeout";
    public const string ToolError = "tool-error";

    // Pre-check codes (gateway step 1): the run itself cannot accept work right now. Never recorded as a step —
    // there is no lease to act under, so AgentRunEntity itself refuses any mutation at this point.
    public const string RunNotRunning = "run-not-running";
    public const string LeaseNotHeld = "lease-not-held";

    // marine-intelligence/05 — the approved-action path (ToolGateway.InvokeApprovedAsync, CreateServiceRequestTool).
    /// <summary>The arguments rebuilt from the stored proposal at execution time hash differently than the
    /// grant recorded at approval time — the proposal changed (or was tampered) in between; never executed.</summary>
    public const string GrantMismatch = "grant-mismatch";
    /// <summary>The SR internal endpoint returned 422 — a definite validation failure (decision 8).</summary>
    public const string SrValidationFailed = "sr-validation-failed";
    /// <summary>The SR internal endpoint returned 404 — the vessel is not owned by this owner (decision 8).</summary>
    public const string SrVesselNotOwned = "vessel-not-owned";
    /// <summary>The SR internal endpoint returned 401 — the caller secret was missing, wrong, or unconfigured
    /// on the SR side. A definite failure, never an unknown outcome.</summary>
    public const string SrCallerUnauthorized = "sr-caller-unauthorized";
    /// <summary>Timeout, 5xx, or network error reaching the SR internal endpoint — the real outcome is unknown
    /// and must be reconciled (decision 8/9).</summary>
    public const string SrUnavailable = "sr-unavailable";
}
