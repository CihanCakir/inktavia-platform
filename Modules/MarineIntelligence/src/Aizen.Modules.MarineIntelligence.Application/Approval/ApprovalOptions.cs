namespace Aizen.Modules.MarineIntelligence.Application.Approval;

/// <summary>Bound from <c>MarineIntelligence:Approval</c> (marine-intelligence/05, decisions 1, 3, 9).</summary>
public sealed class ApprovalOptions
{
    public const string SectionName = "MarineIntelligence:Approval";

    /// <summary>How long the owner has to approve or reject before the run auto-expires (decision 1).</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromHours(72);

    /// <summary>How long one grant stays Active before it expires unconsumed (decision 3).</summary>
    public TimeSpan GrantTtl { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Lease held while the approved action executes — scaled per reconciliation attempt for
    /// back-off (decision 9): attempt 1 uses this value, attempt 2 doubles it, attempt 3 quadruples it.</summary>
    public TimeSpan ActionLease { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>At most this many reconciliation replays before an unresolved outcome escalates to
    /// <c>NeedsAttention</c> (decision 9).</summary>
    public int MaxReconciliationAttempts { get; set; } = 3;

    /// <summary>The SR create call's own timeout (decision: Scope, <c>CreateServiceRequestTool</c>).</summary>
    public TimeSpan CreateServiceRequestTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Shared secret sent as <c>X-Aizen-Internal-Secret</c> to the SR internal create endpoint
    /// (decision 6). Empty by default — unconfigured dev pods still start; every approved action then fails
    /// closed with <c>sr-caller-unauthorized</c> instead of ever calling an unauthenticated write.</summary>
    public string CallerSecret { get; set; } = string.Empty;
}
