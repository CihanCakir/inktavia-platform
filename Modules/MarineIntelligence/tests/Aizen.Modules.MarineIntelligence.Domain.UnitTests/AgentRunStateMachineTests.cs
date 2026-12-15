using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Domain.UnitTests;

public sealed class AgentRunStateMachineTests
{
    private const string Pod1 = "pod-1";
    private const string Pod2 = "pod-2";
    private static readonly DateTime T0 = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    private static readonly AgentToolCall Read = new("GetVesselContext", "1", AgentActionLevel.Read, "hash-read");
    private static readonly AgentToolCall Create =
        new("CreateServiceRequest", "1", AgentActionLevel.ExecuteLow, "hash-create", "idem-1");

    // ── Creation and the transition table ────────────────────────────────────────────────────────────────

    [Fact]
    public void New_run_is_created_without_owner_lease()
    {
        var run = AgentRunEntity.Create(ownerUserId: 42, vesselId: 7);

        run.Status.Should().Be(AgentRunStatus.Created);
        run.OwnerUserId.Should().Be(42);
        run.VesselId.Should().Be(7);
        run.LeaseOwner.Should().BeNull();
        run.IsFinished.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 7, 20)]
    [InlineData(42, 0, 20)]
    [InlineData(42, 7, 0)]
    [InlineData(42, 7, 101)]
    public void Create_rejects_invalid_arguments(long owner, long vessel, int maxSteps)
    {
        var act = () => AgentRunEntity.Create(owner, vessel, maxSteps);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Transition_table_is_exactly_the_documented_one()
    {
        var allowed = new HashSet<(AgentRunStatus, AgentRunStatus)>
        {
            (AgentRunStatus.Created, AgentRunStatus.Running),
            (AgentRunStatus.Created, AgentRunStatus.Cancelled),
            (AgentRunStatus.Running, AgentRunStatus.AwaitingUserInput),
            (AgentRunStatus.Running, AgentRunStatus.AwaitingApproval),
            (AgentRunStatus.Running, AgentRunStatus.Succeeded),
            (AgentRunStatus.Running, AgentRunStatus.Failed),
            (AgentRunStatus.Running, AgentRunStatus.Cancelled),
            (AgentRunStatus.AwaitingUserInput, AgentRunStatus.Running),
            (AgentRunStatus.AwaitingUserInput, AgentRunStatus.Cancelled),
            (AgentRunStatus.AwaitingApproval, AgentRunStatus.Executing),
            (AgentRunStatus.AwaitingApproval, AgentRunStatus.Expired),
            (AgentRunStatus.AwaitingApproval, AgentRunStatus.Cancelled),
            (AgentRunStatus.Executing, AgentRunStatus.Running),
            (AgentRunStatus.Executing, AgentRunStatus.OutcomeUnknown),
            (AgentRunStatus.Executing, AgentRunStatus.Cancelled),
            (AgentRunStatus.OutcomeUnknown, AgentRunStatus.Running),
            (AgentRunStatus.OutcomeUnknown, AgentRunStatus.NeedsAttention),
            (AgentRunStatus.OutcomeUnknown, AgentRunStatus.Cancelled),
        };

        foreach (var from in System.Enum.GetValues<AgentRunStatus>())
        foreach (var to in System.Enum.GetValues<AgentRunStatus>())
            AgentRunEntity.CanTransition(from, to).Should().Be(allowed.Contains((from, to)), $"{from} -> {to}");
    }

    public static TheoryData<AgentRunStatus, string> IllegalOperations()
    {
        var legal = new Dictionary<string, AgentRunStatus[]>
        {
            ["Start"] = new[] { AgentRunStatus.Created },
            ["BeginModelCall"] = new[] { AgentRunStatus.Running },
            ["RequestUserInput"] = new[] { AgentRunStatus.Running },
            ["ResumeWithUserInput"] = new[] { AgentRunStatus.AwaitingUserInput },
            ["RequestApproval"] = new[] { AgentRunStatus.Running },
            ["ExpireApproval"] = new[] { AgentRunStatus.AwaitingApproval },
            ["BeginApprovedAction"] = new[] { AgentRunStatus.AwaitingApproval },
            ["CompleteApprovedAction"] = new[] { AgentRunStatus.Executing },
            ["MarkOutcomeUnknown"] = new[] { AgentRunStatus.Executing },
            ["ResolveUnknownOutcome"] = new[] { AgentRunStatus.OutcomeUnknown },
            ["EscalateUnknownOutcome"] = new[] { AgentRunStatus.OutcomeUnknown },
            ["Succeed"] = new[] { AgentRunStatus.Running },
            ["Fail"] = new[] { AgentRunStatus.Running },
        };

        var data = new TheoryData<AgentRunStatus, string>();
        foreach (var status in System.Enum.GetValues<AgentRunStatus>())
        foreach (var (operation, from) in legal)
            if (!from.Contains(status))
                data.Add(status, operation);
        return data;
    }

    [Theory]
    [MemberData(nameof(IllegalOperations))]
    public void Operation_outside_its_status_is_rejected_and_changes_nothing(AgentRunStatus status, string operation)
    {
        var run = RunIn(status);
        var revision = run.Revision;
        var steps = run.Steps.Count;

        Action act = operation switch
        {
            "Start" => () => run.Start(Pod1, T0, Lease),
            "BeginModelCall" => () => run.BeginModelCall(Pod1, T0),
            "RequestUserInput" => () => run.RequestUserInput(Pod1, T0),
            "ResumeWithUserInput" => () => run.ResumeWithUserInput(T0),
            "RequestApproval" => () => run.RequestApproval(Pod1, T0, T0.AddMinutes(10)),
            "ExpireApproval" => () => run.ExpireApproval(T0.AddHours(1)),
            "BeginApprovedAction" => () => run.BeginApprovedAction(Pod1, T0, Lease, Create, 1),
            "CompleteApprovedAction" => () => run.CompleteApprovedAction(Pod1, T0, true),
            "MarkOutcomeUnknown" => () => run.MarkOutcomeUnknown(Pod1, T0),
            "ResolveUnknownOutcome" => () => run.ResolveUnknownOutcome(Pod1, T0, true),
            "EscalateUnknownOutcome" => () => run.EscalateUnknownOutcome(Pod1, T0, "not_found"),
            "Succeed" => () => run.Succeed(Pod1, T0),
            "Fail" => () => run.Fail(Pod1, T0, "boom"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        ShouldBreak(act, AgentRunRuleCodes.IllegalTransition);
        run.Status.Should().Be(status);
        run.Revision.Should().Be(revision);
        run.Steps.Should().HaveCount(steps);
    }

    // ── Steps ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Steps_are_sequential_and_numbered()
    {
        var run = Running();

        var first = run.BeginModelCall(Pod1, T0);
        ShouldBreak(() => run.BeginModelCall(Pod1, T0), AgentRunRuleCodes.StepAlreadyOpen);
        ShouldBreak(() => run.Succeed(Pod1, T0), AgentRunRuleCodes.StepAlreadyOpen);

        run.CompleteStep(Pod1, T0.AddSeconds(5), succeeded: true, "ok");
        var second = run.BeginToolCall(Pod1, T0.AddSeconds(6), Read);

        first.Sequence.Should().Be(1);
        first.Status.Should().Be(AgentExecutionStatus.Succeeded);
        first.CompletedAt.Should().Be(T0.AddSeconds(5));
        second.Sequence.Should().Be(2);
        second.ToolInvocation!.ToolName.Should().Be("GetVesselContext");
        second.ToolInvocation.Status.Should().Be(AgentExecutionStatus.Started);
        run.StepCount.Should().Be(2);
    }

    [Fact]
    public void Step_limit_is_enforced_for_every_kind_of_work()
    {
        var run = Running(maxSteps: 1);
        run.BeginModelCall(Pod1, T0);
        run.CompleteStep(Pod1, T0, succeeded: true);

        ShouldBreak(() => run.BeginModelCall(Pod1, T0), AgentRunRuleCodes.StepLimitReached);
        ShouldBreak(() => run.BeginToolCall(Pod1, T0, Read), AgentRunRuleCodes.StepLimitReached);

        run.RequestApproval(Pod1, T0, T0.AddMinutes(10));
        ShouldBreak(() => run.BeginApprovedAction(Pod1, T0, Lease, Create, 1), AgentRunRuleCodes.StepLimitReached);
        run.Status.Should().Be(AgentRunStatus.AwaitingApproval);
    }

    [Fact]
    public void Every_change_bumps_the_revision()
    {
        var run = AgentRunEntity.Create(42, 7);
        var seen = new List<int> { run.Revision };

        run.Start(Pod1, T0, Lease); seen.Add(run.Revision);
        run.AcquireLease(Pod1, T0, Lease); seen.Add(run.Revision);
        run.BeginModelCall(Pod1, T0); seen.Add(run.Revision);
        run.CompleteStep(Pod1, T0, true); seen.Add(run.Revision); // changes only the child row otherwise
        run.Cancel(T0); seen.Add(run.Revision);

        seen.Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
    }

    // ── Approval and side effects ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Side_effecting_tool_cannot_start_without_approval()
    {
        var run = Running();

        ShouldBreak(() => run.BeginToolCall(Pod1, T0, Create), AgentRunRuleCodes.ApprovalRequired);
        run.Steps.Should().BeEmpty();
    }

    [Theory]
    [InlineData(AgentActionLevel.Read)]
    [InlineData(AgentActionLevel.Prepare)]
    [InlineData(AgentActionLevel.ExecuteProtected)]
    [InlineData(AgentActionLevel.Financial)]
    public void Only_levels_up_to_the_ceiling_with_side_effects_use_the_approval_path(AgentActionLevel level)
    {
        var run = RunIn(AgentRunStatus.AwaitingApproval);

        ShouldBreak(
            () => run.BeginApprovedAction(Pod1, T0, Lease, Create with { ActionLevel = level }, 1),
            AgentRunRuleCodes.ActionLevelNotAllowed);
        run.Status.Should().Be(AgentRunStatus.AwaitingApproval);
    }

    [Fact]
    public void Approved_action_needs_a_grant_and_an_idempotency_key()
    {
        var run = RunIn(AgentRunStatus.AwaitingApproval);

        ShouldBreak(() => run.BeginApprovedAction(Pod1, T0, Lease, Create, 0), AgentRunRuleCodes.ApprovalRequired);
        var noKey = () => run.BeginApprovedAction(Pod1, T0, Lease, Create with { IdempotencyKey = null }, 1);
        noKey.Should().Throw<ArgumentException>();
        run.Status.Should().Be(AgentRunStatus.AwaitingApproval);
        run.LeaseOwner.Should().BeNull();
    }

    [Fact]
    public void Approved_action_records_the_grant_and_returns_to_running()
    {
        var run = RunIn(AgentRunStatus.AwaitingApproval);

        var step = run.BeginApprovedAction(Pod1, T0, Lease, Create, approvalGrantId: 99);

        run.Status.Should().Be(AgentRunStatus.Executing);
        run.LeaseOwner.Should().Be(Pod1);
        step.ToolInvocation!.ApprovalGrantId.Should().Be(99);
        step.ToolInvocation.IdempotencyKey.Should().Be("idem-1");

        run.CompleteApprovedAction(Pod1, T0.AddSeconds(3), succeeded: false, "rejected_by_module");

        run.Status.Should().Be(AgentRunStatus.Running);
        step.Status.Should().Be(AgentExecutionStatus.Failed);
        step.ToolInvocation.ResultCode.Should().Be("rejected_by_module");
    }

    [Fact]
    public void Approval_cannot_be_used_after_it_expired_and_expires_only_then()
    {
        var run = RunIn(AgentRunStatus.AwaitingApproval); // expires at T0 + 10 min

        ShouldBreak(() => run.ExpireApproval(T0.AddMinutes(9)), AgentRunRuleCodes.ApprovalNotExpired);
        ShouldBreak(
            () => run.BeginApprovedAction(Pod1, T0.AddMinutes(10), Lease, Create, 1),
            AgentRunRuleCodes.ApprovalExpired);

        run.ExpireApproval(T0.AddMinutes(10));

        run.Status.Should().Be(AgentRunStatus.Expired);
        run.IsFinished.Should().BeTrue();
        run.CompletedAt.Should().Be(T0.AddMinutes(10));
    }

    // ── mi/05 decision 10: RecordRejectedToolCall ────────────────────────────────────────────────────────

    [Fact]
    public void Rejected_tool_call_is_audited_as_an_already_closed_failed_step_and_counts_toward_the_budget()
    {
        var run = Running(maxSteps: 1);

        var step = run.RecordRejectedToolCall(Pod1, T0, Create, "approval-required");

        step.Status.Should().Be(AgentExecutionStatus.Failed);
        step.ToolInvocation!.ResultCode.Should().Be("approval-required");
        run.StepCount.Should().Be(1);
        // the step budget is now exhausted — a second rejected call has nothing left to spend.
        ShouldBreak(() => run.RecordRejectedToolCall(Pod1, T0, Create, "approval-required"), AgentRunRuleCodes.StepLimitReached);
    }

    [Fact]
    public void Rejected_tool_call_is_valid_from_AwaitingApproval_with_no_lease_check()
    {
        var run = RunIn(AgentRunStatus.AwaitingApproval);
        run.LeaseOwner.Should().BeNull(); // AwaitingApproval holds no lease — confirms there is nothing to check.

        var step = run.RecordRejectedToolCall("some-other-executor", T0, Create, "grant-mismatch");

        step.ToolInvocation!.ResultCode.Should().Be("grant-mismatch");
        run.Status.Should().Be(AgentRunStatus.AwaitingApproval); // never moved by this call.
    }

    [Theory]
    [InlineData(AgentRunStatus.Succeeded)]
    [InlineData(AgentRunStatus.Failed)]
    [InlineData(AgentRunStatus.Executing)]
    public void Rejected_tool_call_is_refused_outside_Running_or_AwaitingApproval(AgentRunStatus status)
    {
        var run = RunIn(status);

        ShouldBreak(() => run.RecordRejectedToolCall(Pod1, T0, Create, "approval-required"), AgentRunRuleCodes.IllegalTransition);
    }

    // ── mi/05 decision 9: reconciliation attempt counter ─────────────────────────────────────────────────

    [Fact]
    public void A_fresh_approved_action_resets_the_reconciliation_counter()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);
        run.IncrementReconciliationAttempt(Pod1, T0);
        run.ReconciliationAttempts.Should().Be(1);
        run.ResolveUnknownOutcome(Pod1, T0, succeeded: false, "sr-validation-failed");
        run.RequestApproval(Pod1, T0, T0.AddMinutes(10));

        run.BeginApprovedAction(Pod1, T0, Lease, Create, approvalGrantId: 2);

        run.ReconciliationAttempts.Should().Be(0);
    }

    [Fact]
    public void Reconciliation_attempt_requires_OutcomeUnknown_and_the_current_lease_holder()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);

        ShouldBreak(() => run.IncrementReconciliationAttempt(Pod2, T0), AgentRunRuleCodes.LeaseNotHeld);

        run.IncrementReconciliationAttempt(Pod1, T0);
        run.IncrementReconciliationAttempt(Pod1, T0);
        run.ReconciliationAttempts.Should().Be(2);
    }

    [Fact]
    public void Waiting_for_the_user_holds_no_lease()
    {
        var run = Running();
        run.RequestUserInput(Pod1, T0);
        run.LeaseOwner.Should().BeNull();

        run.ResumeWithUserInput(T0.AddHours(3));
        ShouldBreak(() => run.BeginModelCall(Pod2, T0.AddHours(3)), AgentRunRuleCodes.LeaseNotHeld);

        run.AcquireLease(Pod2, T0.AddHours(3), Lease);
        run.BeginModelCall(Pod2, T0.AddHours(3)).Sequence.Should().Be(1);
    }

    [Fact]
    public void Unknown_outcome_stays_open_until_reconciled()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);
        var step = run.Steps.Single();

        step.Status.Should().Be(AgentExecutionStatus.OutcomeUnknown);
        step.IsOpen.Should().BeTrue();
        step.CompletedAt.Should().BeNull();

        run.ResolveUnknownOutcome(Pod1, T0.AddMinutes(1), succeeded: true, "found");

        run.Status.Should().Be(AgentRunStatus.Running);
        step.Status.Should().Be(AgentExecutionStatus.Succeeded);
        step.ToolInvocation!.CompletedAt.Should().Be(T0.AddMinutes(1));
    }

    [Fact]
    public void Unresolvable_outcome_needs_attention_and_stays_recorded_as_unknown()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);

        run.EscalateUnknownOutcome(Pod1, T0.AddMinutes(1), "not_found");

        run.Status.Should().Be(AgentRunStatus.NeedsAttention);
        run.IsFinished.Should().BeTrue();
        run.FailureCode.Should().Be("not_found");
        run.Steps.Single().Status.Should().Be(AgentExecutionStatus.OutcomeUnknown);
    }

    // ── Single owner and recovery ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Only_the_lease_holder_can_work_on_the_run()
    {
        var run = Running();

        ShouldBreak(() => run.AcquireLease(Pod2, T0, Lease), AgentRunRuleCodes.LeaseHeldByAnother);
        ShouldBreak(() => run.Recover(Pod2, T0, Lease), AgentRunRuleCodes.LeaseHeldByAnother);
        ShouldBreak(() => run.BeginModelCall(Pod2, T0), AgentRunRuleCodes.LeaseNotHeld);

        run.BeginModelCall(Pod1, T0);
        ShouldBreak(() => run.CompleteStep(Pod2, T0, true), AgentRunRuleCodes.LeaseNotHeld);
    }

    [Fact]
    public void Expired_lease_cannot_start_new_work_but_can_record_a_finished_one()
    {
        var run = Running();
        run.BeginModelCall(Pod1, T0);
        var late = T0 + Lease + TimeSpan.FromSeconds(1);

        run.CompleteStep(Pod1, late, succeeded: true);

        ShouldBreak(() => run.BeginModelCall(Pod1, late), AgentRunRuleCodes.LeaseNotHeld);
        run.AcquireLease(Pod1, late, Lease);
        run.BeginModelCall(Pod1, late).Sequence.Should().Be(2);
    }

    [Fact]
    public void Unfinished_work_can_only_be_taken_over_through_recovery()
    {
        var run = Running();
        run.BeginModelCall(Pod1, T0);

        ShouldBreak(
            () => run.AcquireLease(Pod2, T0.AddMinutes(5), Lease), AgentRunRuleCodes.StepAlreadyOpen);
    }

    [Fact]
    public void Recovering_a_read_step_abandons_it_and_lets_it_be_repeated()
    {
        var run = Running();
        var lost = run.BeginToolCall(Pod1, T0, Read);

        run.Recover(Pod2, T0.AddMinutes(5), Lease);

        run.Status.Should().Be(AgentRunStatus.Running);
        run.LeaseOwner.Should().Be(Pod2);
        lost.Status.Should().Be(AgentExecutionStatus.Abandoned);
        ShouldBreak(() => run.CompleteStep(Pod1, T0.AddMinutes(5), true), AgentRunRuleCodes.LeaseNotHeld);
        run.BeginToolCall(Pod2, T0.AddMinutes(5), Read).Sequence.Should().Be(2);
    }

    [Fact]
    public void Recovering_a_side_effect_never_repeats_it()
    {
        var run = RunIn(AgentRunStatus.Executing);

        run.Recover(Pod2, T0.AddMinutes(5), Lease);

        run.Status.Should().Be(AgentRunStatus.OutcomeUnknown);
        run.LeaseOwner.Should().Be(Pod2);
        ShouldBreak(
            () => run.CompleteApprovedAction(Pod1, T0.AddMinutes(5), true), AgentRunRuleCodes.IllegalTransition);
        ShouldBreak(
            () => run.ResolveUnknownOutcome(Pod1, T0.AddMinutes(5), true), AgentRunRuleCodes.LeaseNotHeld);
    }

    [Fact]
    public void Unknown_outcome_can_be_picked_up_by_a_new_owner()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);

        run.Recover(Pod2, T0.AddMinutes(5), Lease);
        run.ResolveUnknownOutcome(Pod2, T0.AddMinutes(5), succeeded: true);

        run.Status.Should().Be(AgentRunStatus.Running);
    }

    [Theory]
    [InlineData(AgentRunStatus.Created)]
    [InlineData(AgentRunStatus.AwaitingUserInput)]
    [InlineData(AgentRunStatus.AwaitingApproval)]
    [InlineData(AgentRunStatus.Succeeded)]
    [InlineData(AgentRunStatus.Cancelled)]
    public void Waiting_or_finished_runs_are_not_recoverable(AgentRunStatus status)
    {
        var run = RunIn(status);

        ShouldBreak(() => run.Recover(Pod2, T0.AddHours(1), Lease), AgentRunRuleCodes.IllegalTransition);
    }

    // ── Cancel ───────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(AgentRunStatus.Created)]
    [InlineData(AgentRunStatus.Running)]
    [InlineData(AgentRunStatus.AwaitingUserInput)]
    [InlineData(AgentRunStatus.AwaitingApproval)]
    public void Cancel_ends_a_run_with_nothing_in_flight_at_once(AgentRunStatus status)
    {
        var run = RunIn(status);

        run.Cancel(T0);

        run.Status.Should().Be(AgentRunStatus.Cancelled);
        run.LeaseOwner.Should().BeNull();
        run.CompletedAt.Should().Be(T0);
        ShouldBreak(() => run.BeginModelCall(Pod1, T0), AgentRunRuleCodes.IllegalTransition);
        ShouldBreak(
            () => run.BeginApprovedAction(Pod1, T0, Lease, Create, 1), AgentRunRuleCodes.IllegalTransition);
    }

    [Fact]
    public void Cancel_abandons_an_open_read_step_and_the_late_result_is_refused()
    {
        var run = Running();
        var step = run.BeginToolCall(Pod1, T0, Read);

        run.Cancel(T0);

        step.Status.Should().Be(AgentExecutionStatus.Abandoned);
        ShouldBreak(() => run.CompleteStep(Pod1, T0, true), AgentRunRuleCodes.IllegalTransition);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cancel_during_a_side_effect_records_the_real_result_then_ends_the_run(bool succeeded)
    {
        var run = RunIn(AgentRunStatus.Executing);

        run.Cancel(T0);

        run.Status.Should().Be(AgentRunStatus.Executing, "an action in flight is not considered cancelled");
        run.CancelRequestedAt.Should().Be(T0);

        run.CompleteApprovedAction(Pod1, T0.AddSeconds(2), succeeded);

        run.Status.Should().Be(AgentRunStatus.Cancelled);
        run.Steps.Single().Status.Should()
            .Be(succeeded ? AgentExecutionStatus.Succeeded : AgentExecutionStatus.Failed);
    }

    [Fact]
    public void Cancel_with_unknown_outcome_waits_for_reconciliation()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);

        run.Cancel(T0);
        run.Status.Should().Be(AgentRunStatus.OutcomeUnknown);

        run.ResolveUnknownOutcome(Pod1, T0, succeeded: true);

        run.Status.Should().Be(AgentRunStatus.Cancelled);
    }

    [Fact]
    public void Unresolvable_outcome_wins_over_a_cancel_request()
    {
        var run = RunIn(AgentRunStatus.OutcomeUnknown);
        run.Cancel(T0);

        run.EscalateUnknownOutcome(Pod1, T0, "not_found");

        run.Status.Should().Be(AgentRunStatus.NeedsAttention);
    }

    [Fact]
    public void Cancel_is_idempotent()
    {
        var pending = RunIn(AgentRunStatus.Executing);
        pending.Cancel(T0);
        var revision = pending.Revision;
        pending.Cancel(T0.AddMinutes(1));
        pending.CancelRequestedAt.Should().Be(T0);
        pending.Revision.Should().Be(revision);

        var done = RunIn(AgentRunStatus.Cancelled);
        var act = () => done.Cancel(T0.AddMinutes(1));
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(AgentRunStatus.Succeeded)]
    [InlineData(AgentRunStatus.Failed)]
    [InlineData(AgentRunStatus.Expired)]
    [InlineData(AgentRunStatus.NeedsAttention)]
    public void Finished_run_cannot_be_cancelled(AgentRunStatus status)
    {
        var run = RunIn(status);

        ShouldBreak(() => run.Cancel(T0), AgentRunRuleCodes.IllegalTransition);
        run.Status.Should().Be(status);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────────

    private static AgentRunEntity Running(int maxSteps = AgentRunEntity.DefaultMaxSteps)
    {
        var run = AgentRunEntity.Create(42, 7, maxSteps);
        run.Start(Pod1, T0, Lease);
        return run;
    }

    /// <summary>Drives a run into <paramref name="status"/> using only public operations.</summary>
    private static AgentRunEntity RunIn(AgentRunStatus status)
    {
        if (status == AgentRunStatus.Created) return AgentRunEntity.Create(42, 7);

        var run = Running();
        switch (status)
        {
            case AgentRunStatus.Running: break;
            case AgentRunStatus.AwaitingUserInput: run.RequestUserInput(Pod1, T0); break;
            case AgentRunStatus.Succeeded: run.Succeed(Pod1, T0); break;
            case AgentRunStatus.Failed: run.Fail(Pod1, T0, "boom"); break;
            case AgentRunStatus.Cancelled: run.Cancel(T0); break;
            default:
                run.RequestApproval(Pod1, T0, T0.AddMinutes(10));
                if (status == AgentRunStatus.AwaitingApproval) break;
                if (status == AgentRunStatus.Expired) { run.ExpireApproval(T0.AddMinutes(10)); break; }
                run.BeginApprovedAction(Pod1, T0, Lease, Create, 1);
                if (status == AgentRunStatus.Executing) break;
                run.MarkOutcomeUnknown(Pod1, T0, "timeout");
                if (status == AgentRunStatus.NeedsAttention) run.EscalateUnknownOutcome(Pod1, T0, "not_found");
                break;
        }

        run.Status.Should().Be(status);
        return run;
    }

    private static void ShouldBreak(Action act, string code)
        => act.Should().Throw<AgentRunRuleException>().Which.Code.Should().Be(code);
}
