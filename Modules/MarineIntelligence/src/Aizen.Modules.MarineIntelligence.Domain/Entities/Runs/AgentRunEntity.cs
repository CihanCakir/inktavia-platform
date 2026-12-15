using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;

namespace Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;

/// <summary>
/// Aggregate root of one agent run. The database row is the source of truth for the run: nothing is held in
/// memory while it waits for the user.
/// <list type="bullet">
/// <item>Status changes only along <see cref="CanTransition"/>.</item>
/// <item>One executor at a time: new work needs an unexpired lease. Every change bumps <see cref="Revision"/>, so
/// the row's concurrency token also covers changes made to steps and tool invocations.</item>
/// <item>A side-effecting action starts only from <see cref="AgentRunStatus.AwaitingApproval"/>.</item>
/// <item>After a cancel request no new step starts. An action already in flight is not considered cancelled: its
/// real result is recorded first, and the run then ends as cancelled.</item>
/// </list>
/// Time is passed in by the caller and must be UTC.
/// </summary>
[DocumentationInfo("Agent run entity", "Durable state machine of one agent run on behalf of a vessel owner.")]
[NoMessagebusSync]
public sealed class AgentRunEntity : AizenEntityWithAudit
{
    public const int DefaultMaxSteps = 20;
    public const int MaxStepsCeiling = 100;

    /// <summary>Highest action level a run may execute. Anything above it is rejected even with an approval.</summary>
    public const AgentActionLevel HighestAllowedActionLevel = AgentActionLevel.ExecuteLow;

    private static readonly IReadOnlyDictionary<AgentRunStatus, AgentRunStatus[]> Transitions =
        new Dictionary<AgentRunStatus, AgentRunStatus[]>
        {
            [AgentRunStatus.Created] = new[] { AgentRunStatus.Running, AgentRunStatus.Cancelled },
            [AgentRunStatus.Running] = new[]
            {
                AgentRunStatus.AwaitingUserInput, AgentRunStatus.AwaitingApproval,
                AgentRunStatus.Succeeded, AgentRunStatus.Failed, AgentRunStatus.Cancelled,
            },
            [AgentRunStatus.AwaitingUserInput] = new[] { AgentRunStatus.Running, AgentRunStatus.Cancelled },
            [AgentRunStatus.AwaitingApproval] = new[]
            {
                AgentRunStatus.Executing, AgentRunStatus.Expired, AgentRunStatus.Cancelled,
            },
            [AgentRunStatus.Executing] = new[]
            {
                AgentRunStatus.Running, AgentRunStatus.OutcomeUnknown, AgentRunStatus.Cancelled,
            },
            [AgentRunStatus.OutcomeUnknown] = new[]
            {
                AgentRunStatus.Running, AgentRunStatus.NeedsAttention, AgentRunStatus.Cancelled,
            },
        };

    private readonly List<AgentStepEntity> _steps = new();

    private AgentRunEntity() { }

    public long OwnerUserId { get; private set; }
    public long VesselId { get; private set; }
    /// <summary>Set once, at construction. This is a pure audit/display timestamp (bff-marine-mobile/01's
    /// polled DTO needs it) with no bearing on any state-transition rule, so — unlike every transition method
    /// on this entity — it deliberately does NOT take an injected <c>utcNow</c>: doing so would mean threading a
    /// time parameter through <see cref="Create"/> and its ~40 call sites for a field no test asserts on.</summary>
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;
    public AgentRunStatus Status { get; private set; }
    public int MaxSteps { get; private set; }
    public int StepCount { get; private set; }
    /// <summary>Increases on every change to the run or its children.</summary>
    public int Revision { get; private set; }
    public string? LeaseOwner { get; private set; }
    public DateTime? LeaseExpiresAt { get; private set; }
    public DateTime? ApprovalExpiresAt { get; private set; }
    public DateTime? CancelRequestedAt { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public string? FailureCode { get; private set; }

    /// <summary>marine-intelligence/05, decision 9: how many times reconciliation has replayed the approved
    /// action while this run was <see cref="AgentRunStatus.OutcomeUnknown"/>. Reset implicitly — a run only ever
    /// reaches <c>OutcomeUnknown</c> once per approved-action attempt, and a fresh attempt starts from a fresh
    /// <c>BeginApprovedAction</c> (which does not touch this counter) after a new approval. Capped by the
    /// reconciliation sweep's own max-attempts config, not by this entity.</summary>
    public int ReconciliationAttempts { get; private set; }

    public IReadOnlyCollection<AgentStepEntity> Steps => _steps.AsReadOnly();

    public bool IsFinished => !Transitions.ContainsKey(Status);

    public static bool CanTransition(AgentRunStatus from, AgentRunStatus to)
        => Transitions.TryGetValue(from, out var targets) && targets.Contains(to);

    public static AgentRunEntity Create(long ownerUserId, long vesselId, int maxSteps = DefaultMaxSteps)
    {
        if (ownerUserId <= 0) throw new ArgumentOutOfRangeException(nameof(ownerUserId));
        if (vesselId <= 0) throw new ArgumentOutOfRangeException(nameof(vesselId));
        if (maxSteps is < 1 or > MaxStepsCeiling) throw new ArgumentOutOfRangeException(nameof(maxSteps));

        return new AgentRunEntity
        {
            OwnerUserId = ownerUserId,
            VesselId = vesselId,
            MaxSteps = maxSteps,
            Status = AgentRunStatus.Created,
            IsActive = true,
        };
    }

    // ── Ownership ────────────────────────────────────────────────────────────────────────────────────────

    public void Start(string executorId, DateTime utcNow, TimeSpan leaseDuration)
    {
        EnsureStatus(AgentRunStatus.Created);
        SetLease(executorId, utcNow, leaseDuration);
        StartedAt = utcNow;
        MoveTo(AgentRunStatus.Running, utcNow);
    }

    /// <summary>Takes a free or expired lease, or extends the caller's own one.</summary>
    public void AcquireLease(string executorId, DateTime utcNow, TimeSpan leaseDuration)
    {
        EnsureStatus(AgentRunStatus.Running, AgentRunStatus.Executing, AgentRunStatus.OutcomeUnknown);
        if (HasActiveLease(utcNow) && !IsLeaseOwner(executorId))
            throw Rule(AgentRunRuleCodes.LeaseHeldByAnother, "Another executor holds this run.");

        // Taking over someone else's unfinished work goes through Recover, which settles the open step first.
        if (!IsLeaseOwner(executorId) && OpenStep is not null)
            throw Rule(AgentRunRuleCodes.StepAlreadyOpen, "The run has unfinished work; it has to be recovered.");

        SetLease(executorId, utcNow, leaseDuration);
        Touch();
    }

    /// <summary>
    /// Takes over a run whose executor disappeared. An unfinished read or model step is abandoned and may be
    /// repeated; an unfinished side-effecting action is never repeated blindly and becomes an unknown outcome.
    /// </summary>
    public void Recover(string executorId, DateTime utcNow, TimeSpan leaseDuration)
    {
        EnsureStatus(AgentRunStatus.Running, AgentRunStatus.Executing, AgentRunStatus.OutcomeUnknown);
        if (HasActiveLease(utcNow))
            throw Rule(AgentRunRuleCodes.LeaseHeldByAnother, "The current lease has not expired.");

        SetLease(executorId, utcNow, leaseDuration);

        if (Status == AgentRunStatus.Executing)
        {
            RequireOpenStep().Close(AgentExecutionStatus.OutcomeUnknown, "recovered", utcNow);
            MoveTo(AgentRunStatus.OutcomeUnknown, utcNow);
            return;
        }

        if (Status == AgentRunStatus.Running)
            OpenStep?.Close(AgentExecutionStatus.Abandoned, "recovered", utcNow);

        Touch();
    }

    // ── Read / model work ────────────────────────────────────────────────────────────────────────────────

    public AgentStepEntity BeginModelCall(string executorId, DateTime utcNow)
    {
        EnsureCanStartWork(executorId, utcNow);
        return AddStep(AgentStepKind.ModelCall, invocation: null, utcNow);
    }

    /// <summary>Starts a call that changes nothing outside this module.</summary>
    public AgentStepEntity BeginToolCall(string executorId, DateTime utcNow, AgentToolCall call)
    {
        EnsureValid(call);
        EnsureCanStartWork(executorId, utcNow);
        if (call.ActionLevel > AgentActionLevel.Prepare)
            throw Rule(AgentRunRuleCodes.ApprovalRequired, "A side-effecting tool call needs the user's approval.");

        return AddStep(AgentStepKind.ToolCall, ToolInvocationEntity.Start(call, null, utcNow), utcNow);
    }

    /// <summary>
    /// Audits a tool call the gateway rejected before ever executing it (mi/05 decision 10, mi/03 deviation 1):
    /// appends an already-closed failed step with the rejection code and arguments hash, so every attempt is
    /// visible even though no side effect happened. Counts toward the step budget. Valid while <c>Running</c>
    /// (the model tried to reach a tool above <c>Prepare</c>) or <c>AwaitingApproval</c> (a grant-mismatch
    /// caught before <see cref="BeginApprovedAction"/> ever ran — there is no lease to check in that state; the
    /// grant itself is the only legitimate trigger, so no lease-owner check applies there).
    /// </summary>
    public AgentStepEntity RecordRejectedToolCall(string executorId, DateTime utcNow, AgentToolCall call, string resultCode)
    {
        EnsureValid(call);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultCode);

        switch (Status)
        {
            case AgentRunStatus.Running:
                EnsureCanPause(executorId, utcNow);
                break;
            case AgentRunStatus.AwaitingApproval:
                break;
            default:
                throw Rule(AgentRunRuleCodes.IllegalTransition, $"Cannot record a rejected tool call in status {Status}.");
        }
        EnsureStepBudget();

        var step = AddStep(AgentStepKind.ToolCall, ToolInvocationEntity.Start(call, null, utcNow), utcNow);
        step.Close(AgentExecutionStatus.Failed, resultCode, utcNow);
        Touch();
        return step;
    }

    public void CompleteStep(string executorId, DateTime utcNow, bool succeeded, string? resultCode = null)
    {
        EnsureStatus(AgentRunStatus.Running);
        EnsureLeaseOwner(executorId);
        RequireOpenStep().Close(Outcome(succeeded), resultCode, utcNow);
        Touch();
    }

    // ── Waiting for the user ─────────────────────────────────────────────────────────────────────────────

    public void RequestUserInput(string executorId, DateTime utcNow)
    {
        EnsureCanPause(executorId, utcNow);
        ClearLease();
        MoveTo(AgentRunStatus.AwaitingUserInput, utcNow);
    }

    public void ResumeWithUserInput(DateTime utcNow)
    {
        EnsureStatus(AgentRunStatus.AwaitingUserInput);
        MoveTo(AgentRunStatus.Running, utcNow);
    }

    public void RequestApproval(string executorId, DateTime utcNow, DateTime expiresAtUtc)
    {
        EnsureCanPause(executorId, utcNow);
        if (expiresAtUtc <= utcNow) throw new ArgumentOutOfRangeException(nameof(expiresAtUtc));

        ClearLease();
        ApprovalExpiresAt = expiresAtUtc;
        MoveTo(AgentRunStatus.AwaitingApproval, utcNow);
    }

    public void ExpireApproval(DateTime utcNow)
    {
        EnsureStatus(AgentRunStatus.AwaitingApproval);
        if (utcNow < ApprovalExpiresAt)
            throw Rule(AgentRunRuleCodes.ApprovalNotExpired, "The approval window is still open.");

        MoveTo(AgentRunStatus.Expired, utcNow);
    }

    // ── Side-effecting action ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Records the approved action as started. The caller must save this before making the remote call, and must
    /// consume the approval in the same transaction.
    /// </summary>
    public AgentStepEntity BeginApprovedAction(
        string executorId, DateTime utcNow, TimeSpan leaseDuration, AgentToolCall call, long approvalGrantId)
    {
        EnsureValid(call);
        EnsureStatus(AgentRunStatus.AwaitingApproval);
        if (approvalGrantId <= 0)
            throw Rule(AgentRunRuleCodes.ApprovalRequired, "A side-effecting tool call needs the user's approval.");
        if (utcNow >= ApprovalExpiresAt)
            throw Rule(AgentRunRuleCodes.ApprovalExpired, "The approval window has closed.");
        if (call.ActionLevel <= AgentActionLevel.Prepare || call.ActionLevel > HighestAllowedActionLevel)
            throw Rule(AgentRunRuleCodes.ActionLevelNotAllowed, $"Action level {call.ActionLevel} cannot be executed.");
        if (string.IsNullOrWhiteSpace(call.IdempotencyKey))
            throw new ArgumentException("A side-effecting tool call needs an idempotency key.", nameof(call));
        EnsureStepBudget();

        SetLease(executorId, utcNow, leaseDuration);
        ApprovalExpiresAt = null;
        ReconciliationAttempts = 0; // a fresh approved-action attempt — any prior episode's count does not carry over.
        MoveTo(AgentRunStatus.Executing, utcNow);
        return AddStep(AgentStepKind.ToolCall, ToolInvocationEntity.Start(call, approvalGrantId, utcNow), utcNow);
    }

    /// <summary>Records a definite result. Allowed after the lease expired, as long as nobody took the run over.</summary>
    public void CompleteApprovedAction(string executorId, DateTime utcNow, bool succeeded, string? resultCode = null)
    {
        EnsureStatus(AgentRunStatus.Executing);
        SettleAction(executorId, utcNow, succeeded, resultCode);
    }

    public void MarkOutcomeUnknown(string executorId, DateTime utcNow, string? resultCode = null)
    {
        EnsureStatus(AgentRunStatus.Executing);
        EnsureLeaseOwner(executorId);
        RequireOpenStep().Close(AgentExecutionStatus.OutcomeUnknown, resultCode, utcNow);
        MoveTo(AgentRunStatus.OutcomeUnknown, utcNow);
    }

    /// <summary>Reconciliation found out what really happened.</summary>
    public void ResolveUnknownOutcome(string executorId, DateTime utcNow, bool succeeded, string? resultCode = null)
    {
        EnsureStatus(AgentRunStatus.OutcomeUnknown);
        SettleAction(executorId, utcNow, succeeded, resultCode);
    }

    /// <summary>Reconciliation is about to replay the approved action one more time (decision 9). The sweep
    /// calls this right after re-taking the lease (<see cref="Recover"/>) and before replaying, so the attempt
    /// is counted even if the replay itself times out again and the run stays <c>OutcomeUnknown</c>.</summary>
    public void IncrementReconciliationAttempt(string executorId, DateTime utcNow)
    {
        EnsureStatus(AgentRunStatus.OutcomeUnknown);
        EnsureLeaseOwner(executorId);
        ReconciliationAttempts++;
        Touch();
    }

    /// <summary>Reconciliation could not find out; the run stops and a person has to check.</summary>
    public void EscalateUnknownOutcome(string executorId, DateTime utcNow, string reasonCode)
    {
        EnsureStatus(AgentRunStatus.OutcomeUnknown);
        EnsureLeaseOwner(executorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        FailureCode = reasonCode;
        ClearLease();
        MoveTo(AgentRunStatus.NeedsAttention, utcNow);
    }

    // ── Ending ───────────────────────────────────────────────────────────────────────────────────────────

    public void Succeed(string executorId, DateTime utcNow)
    {
        EnsureCanPause(executorId, utcNow);
        ClearLease();
        MoveTo(AgentRunStatus.Succeeded, utcNow);
    }

    public void Fail(string executorId, DateTime utcNow, string failureCode)
    {
        EnsureStatus(AgentRunStatus.Running);
        EnsureLeaseOwner(executorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        OpenStep?.Close(AgentExecutionStatus.Failed, failureCode, utcNow);
        FailureCode = failureCode;
        ClearLease();
        MoveTo(AgentRunStatus.Failed, utcNow);
    }

    /// <summary>
    /// User cancel. Idempotent. Ends the run at once unless a side-effecting action is unresolved; in that case the
    /// request is recorded and the run ends as cancelled once the result is known.
    /// </summary>
    public void Cancel(DateTime utcNow)
    {
        if (Status == AgentRunStatus.Cancelled || (CancelRequestedAt is not null && !IsFinished))
            return;
        if (IsFinished)
            throw Rule(AgentRunRuleCodes.IllegalTransition, $"A run in status {Status} cannot be cancelled.");

        CancelRequestedAt = utcNow;

        if (Status is AgentRunStatus.Executing or AgentRunStatus.OutcomeUnknown)
        {
            Touch();
            return;
        }

        OpenStep?.Close(AgentExecutionStatus.Abandoned, "cancelled", utcNow);
        ClearLease();
        ApprovalExpiresAt = null;
        MoveTo(AgentRunStatus.Cancelled, utcNow);
    }

    // ── Internals ────────────────────────────────────────────────────────────────────────────────────────

    private AgentStepEntity? OpenStep => _steps.SingleOrDefault(step => step.IsOpen);

    private AgentStepEntity RequireOpenStep()
        => OpenStep ?? throw Rule(AgentRunRuleCodes.NoOpenStep, "The run has no open step.");

    private AgentStepEntity AddStep(AgentStepKind kind, ToolInvocationEntity? invocation, DateTime utcNow)
    {
        var step = AgentStepEntity.Start(StepCount + 1, kind, invocation, utcNow);
        _steps.Add(step);
        StepCount++;
        Touch();
        return step;
    }

    private void SettleAction(string executorId, DateTime utcNow, bool succeeded, string? resultCode)
    {
        EnsureLeaseOwner(executorId);
        RequireOpenStep().Close(Outcome(succeeded), resultCode, utcNow);

        if (CancelRequestedAt is not null)
        {
            ClearLease();
            MoveTo(AgentRunStatus.Cancelled, utcNow);
            return;
        }

        MoveTo(AgentRunStatus.Running, utcNow);
    }

    private void EnsureCanStartWork(string executorId, DateTime utcNow)
    {
        EnsureCanPause(executorId, utcNow);
        EnsureStepBudget();
    }

    /// <summary>Running, owned by the caller with an unexpired lease, not being cancelled and nothing open.</summary>
    private void EnsureCanPause(string executorId, DateTime utcNow)
    {
        EnsureStatus(AgentRunStatus.Running);
        EnsureLeaseOwner(executorId);
        if (!HasActiveLease(utcNow))
            throw Rule(AgentRunRuleCodes.LeaseNotHeld, "The lease has expired.");
        if (CancelRequestedAt is not null)
            throw Rule(AgentRunRuleCodes.CancelRequested, "The run is being cancelled.");
        if (OpenStep is not null)
            throw Rule(AgentRunRuleCodes.StepAlreadyOpen, "The previous step is still open.");
    }

    private void EnsureStepBudget()
    {
        if (StepCount >= MaxSteps)
            throw Rule(AgentRunRuleCodes.StepLimitReached, $"The run reached its limit of {MaxSteps} steps.");
    }

    private void EnsureStatus(params AgentRunStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw Rule(AgentRunRuleCodes.IllegalTransition, $"Operation is not allowed in status {Status}.");
    }

    private void MoveTo(AgentRunStatus next, DateTime utcNow)
    {
        if (!CanTransition(Status, next))
            throw Rule(AgentRunRuleCodes.IllegalTransition, $"Cannot move a run from {Status} to {next}.");

        Status = next;
        if (IsFinished) CompletedAt = utcNow;
        Touch();
    }

    private void Touch() => Revision++;

    private bool IsLeaseOwner(string executorId) => string.Equals(LeaseOwner, executorId, StringComparison.Ordinal);

    private bool HasActiveLease(DateTime utcNow) => LeaseOwner is not null && LeaseExpiresAt > utcNow;

    private void EnsureLeaseOwner(string executorId)
    {
        if (LeaseOwner is null || !IsLeaseOwner(executorId))
            throw Rule(AgentRunRuleCodes.LeaseNotHeld, "The caller does not hold this run.");
    }

    private void SetLease(string executorId, DateTime utcNow, TimeSpan leaseDuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executorId);
        if (leaseDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(leaseDuration));

        LeaseOwner = executorId;
        LeaseExpiresAt = utcNow + leaseDuration;
    }

    private void ClearLease()
    {
        LeaseOwner = null;
        LeaseExpiresAt = null;
    }

    private static void EnsureValid(AgentToolCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentException.ThrowIfNullOrWhiteSpace(call.ToolName);
        ArgumentException.ThrowIfNullOrWhiteSpace(call.ToolVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(call.ArgumentsHash);
        if (!System.Enum.IsDefined(call.ActionLevel)) throw new ArgumentOutOfRangeException(nameof(call));
    }

    private static AgentExecutionStatus Outcome(bool succeeded)
        => succeeded ? AgentExecutionStatus.Succeeded : AgentExecutionStatus.Failed;

    private static AgentRunRuleException Rule(string code, string message) => new(code, message);
}
