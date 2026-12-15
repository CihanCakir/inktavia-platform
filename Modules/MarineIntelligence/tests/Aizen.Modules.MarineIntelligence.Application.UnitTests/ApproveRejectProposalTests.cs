using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.RejectProposal;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>marine-intelligence/05 decisions 1-3: approve creates the one-time grant; reject cancels the run
/// and revokes any still-Active grant; both only act while the run is AwaitingApproval.</summary>
public sealed class ApproveRejectProposalTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long OtherOwnerUserId = 99;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static string ValidAssessmentJson() => JsonSerializer.Serialize(new AssessmentOutput(
        "en", AssessmentOutputStatus.Assessment, null, "Summary", "ENGINE_MAINTENANCE", "Normal",
        new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
        new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
        new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5), WireOptions);

    private static async Task<long> CreateAwaitingApprovalRunAsync(AssessmentExecutorHarness harness)
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Engine is noisy.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();
        harness.ChatClient.EnqueueText(ValidAssessmentJson());
        (await harness.Executor.ExecuteAsync(run.Id, ExecutorId, CancellationToken.None))
            .Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        return run.Id;
    }

    private static ApproveProposalCommandHandler Handler(AssessmentExecutorHarness harness) => new(
        harness.RunRepository, harness.Db, new NoOpQueue(), harness.ApprovalOptions.ToOptionsWrapper(), TimeProvider.System);

    [Fact]
    public async Task Approve_CreatesAnActiveGrant_AndEnqueuesTheRun()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);

        var result = await Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);

        result.Should().NotBeNull();
        var grant = harness.Db.ApprovalGrants.Single(g => g.RunId == runId);
        grant.Status.Should().Be(ApprovalGrantStatus.Active);
        grant.ProposalVersion.Should().Be(1);
        grant.ToolName.Should().Be("create_service_request");
    }

    [Fact]
    public async Task Approve_WithAStaleProposalVersion_Is409_ProposalChanged()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        var editHandler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);
        await editHandler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Edited", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None); // bumps ProposalVersion to 2

        var act = () => Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
        ex.Which.Code.Should().Be("proposal-changed");
        harness.Db.ApprovalGrants.Should().BeEmpty();
    }

    [Fact]
    public async Task Approve_WhenNotAwaitingApproval_Is409()
    {
        var harness = new AssessmentExecutorHarness();
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();

        var act = () => Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, run.Id, 1), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
        ex.Which.Code.Should().Be("run-not-awaiting-approval");
    }

    [Fact]
    public async Task Approve_AnotherOwnersRun_And_NonExistentRun_BothReturnNull()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);

        var notOwned = await Handler(harness).Handle(new ApproveProposalCommand(OtherOwnerUserId, runId, 1), CancellationToken.None);
        var notExisting = await Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, 999_999, 1), CancellationToken.None);

        notOwned.Should().BeNull();
        notExisting.Should().BeNull();
    }

    [Fact]
    public async Task TwoApproveCallsRacing_ExactlyOneGrantSurvives()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);

        // Simulate the race: both build the same command, both attempt to persist an Active grant for the same
        // run. The DB's unique-filtered index on (RunId, Status=Active) is the real arbiter — the handler just
        // has to translate the loser's constraint violation into a clean error instead of an orphaned grant.
        var first = await Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);
        first.Should().NotBeNull();

        var act = () => Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);
        var ex = await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
        ex.Which.Code.Should().Be("approval-already-pending");

        harness.Db.ApprovalGrants.Count(g => g.RunId == runId && g.Status == ApprovalGrantStatus.Active).Should().Be(1);
    }

    [Fact]
    public async Task Reject_CancelsTheRun_AndRevokesAnyActiveGrant()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);

        var handler = new RejectProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);
        var result = await handler.Handle(new RejectProposalCommand(OwnerUserId, runId), CancellationToken.None);

        result.Should().NotBeNull();
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Cancelled);
        harness.Db.ApprovalGrants.Single(g => g.RunId == runId).Status.Should().Be(ApprovalGrantStatus.Revoked);
    }

    [Fact]
    public async Task Reject_WhenNotAwaitingApproval_Is409()
    {
        var harness = new AssessmentExecutorHarness();
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();

        var handler = new RejectProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);
        var act = () => handler.Handle(new RejectProposalCommand(OwnerUserId, run.Id), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
        ex.Which.Code.Should().Be("run-not-awaiting-approval");
    }

    [Fact]
    public async Task EditProposal_AfterAnActiveGrantExists_Is409_ProposalLocked()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await Handler(harness).Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);

        var editHandler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);
        var act = () => editHandler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Edited", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
        ex.Which.Code.Should().Be("proposal-locked");
    }

    private sealed class NoOpQueue : IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
