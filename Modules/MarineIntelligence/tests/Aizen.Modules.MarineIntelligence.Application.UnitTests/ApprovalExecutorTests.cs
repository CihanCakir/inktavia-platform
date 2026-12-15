using System.Net;
using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Refit;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// marine-intelligence/05 decisions 8, 9: the approved-action executor path and reconciliation. Drives a real
/// run through assessment (AwaitingApproval), a real grant (via <see cref="ApproveProposalCommandHandler"/>),
/// and a scripted <see cref="IMarineIntelligenceServiceRequestRemoteCall"/> standing in for the SR module.
/// </summary>
public sealed class ApprovalExecutorTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static string ValidAssessmentJson(string categoryCode = "ENGINE_MAINTENANCE") => JsonSerializer.Serialize(
        new AssessmentOutput(
            "en", AssessmentOutputStatus.Assessment, null, "Summary", categoryCode, "Normal",
            new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
            new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
            new ProposalOutput("Engine service", "Please check the engine.", categoryCode, "Normal", "IST", "Marina A"),
            0.8),
        WireOptions);

    private static async Task<long> CreateAwaitingApprovalRunAsync(AssessmentExecutorHarness harness)
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Engine is noisy.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        harness.ChatClient.EnqueueText(ValidAssessmentJson());
        var outcome = await harness.Executor.ExecuteAsync(run.Id, ExecutorId, CancellationToken.None);
        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);

        return run.Id;
    }

    private static async Task ApproveAsync(AssessmentExecutorHarness harness, long runId, int proposalVersion = 1)
    {
        var handler = new ApproveProposalCommandHandler(
            harness.RunRepository, harness.Db, new NoOpQueue(), harness.ApprovalOptions.ToOptionsWrapper(), TimeProvider.System);
        var result = await handler.Handle(new ApproveProposalCommand(OwnerUserId, runId, proposalVersion), CancellationToken.None);
        result.Should().NotBeNull();
    }

    private static ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse> OkResponse(long srId, string status = "Open") =>
        new(new HttpResponseMessage(HttpStatusCode.OK), new CreateMarineIntelligenceServiceRequestRemoteCallResponse(srId, status), new RefitSettings());

    private static ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse> StatusResponse(HttpStatusCode code) =>
        new(new HttpResponseMessage(code), null!, new RefitSettings());

    [Fact]
    public async Task Approved_2xx_Succeeds_AndLinksTheServiceRequestId()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OkResponse(9001));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Succeeded);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Succeeded);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.ServiceRequestId.Should().Be(9001);
        assessment.LastActionError.Should().BeNull();
        harness.Db.ApprovalGrants.Single(g => g.RunId == runId).Outcome.Should().Be(ApprovalGrantOutcome.Succeeded);
    }

    [Fact]
    public async Task Approved_422_ReturnsToAwaitingApproval_WithLastActionError_AndTheGrantNoLongerLocks()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StatusResponse(HttpStatusCode.UnprocessableEntity));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.AwaitingApproval);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.LastActionError.Should().Be(ToolResultCodes.SrValidationFailed);
        harness.Db.ApprovalGrants.Single(g => g.RunId == runId).LocksProposal.Should()
            .BeFalse("a failed grant must not block the owner from editing and approving again");
    }

    [Fact]
    public async Task Approved_404_VesselNotOwned_FailsTheRun_Terminally()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StatusResponse(HttpStatusCode.NotFound));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Failed);
        run.FailureCode.Should().Be(ToolResultCodes.SrVesselNotOwned);
    }

    [Fact]
    public async Task Approved_401_CallerUnauthorized_ReturnsToAwaitingApproval_NotTreatedAsUnknown()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StatusResponse(HttpStatusCode.Unauthorized));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval, "a caller-auth failure is a definite failure, never an unknown outcome needing reconciliation");
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.LastActionError.Should().Be(ToolResultCodes.SrCallerUnauthorized);
    }

    [Fact]
    public async Task Approved_NetworkError_MarksOutcomeUnknown()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>>(_ => throw new HttpRequestException("boom"));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.OutcomeUnknown);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.OutcomeUnknown);
        harness.Db.ApprovalGrants.Single(g => g.RunId == runId).Outcome.Should().BeNull("still unresolved — reconciliation decides later");
    }

    [Fact]
    public async Task Reconciliation_Replay_2xx_Succeeds()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>>(_ => throw new HttpRequestException("boom"));
        await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // -> OutcomeUnknown

        // The sweep would call Recover (new executor id, expired lease) — simulate the same lease takeover here
        // by reusing the fixture's own lease duration semantics: Recover works from any executor id once the
        // original lease is expired. We drive it directly through the executor's own dispatch.
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OkResponse(7777));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Succeeded);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Succeeded);
        harness.Db.Assessments.Single(a => a.RunId == runId).ServiceRequestId.Should().Be(7777);
    }

    [Fact]
    public async Task Reconciliation_Replay_422_ReturnsToAwaitingApproval_AndANewApproveGetsADifferentIdempotencyKey()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        var firstKey = harness.Db.ApprovalGrants.Single(g => g.RunId == runId).IdempotencyKey;
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>>(_ => throw new HttpRequestException("boom"));
        await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // -> OutcomeUnknown

        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StatusResponse(HttpStatusCode.UnprocessableEntity));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.AwaitingApproval);
        harness.Db.Assessments.Single(a => a.RunId == runId).LastActionError.Should().Be(ToolResultCodes.SrValidationFailed);

        // A fresh approve must mint a brand new grant with a different idempotency key — never reuse a failed one.
        await ApproveAsync(harness, runId, proposalVersion: 1);
        var secondKey = harness.Db.ApprovalGrants.Where(g => g.RunId == runId).OrderByDescending(g => g.Id).First().IdempotencyKey;
        secondKey.Should().NotBe(firstKey);
    }

    [Fact]
    public async Task Reconciliation_Replay_404_FailsTheRun()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>>(_ => throw new HttpRequestException("boom"));
        await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // -> OutcomeUnknown

        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StatusResponse(HttpStatusCode.NotFound));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Failed);
        run.FailureCode.Should().Be(ToolResultCodes.SrVesselNotOwned);
    }

    [Fact]
    public async Task Reconciliation_ThreeUnknownsInARow_EscalatesToNeedsAttention()
    {
        var harness = new AssessmentExecutorHarness(approvalOptions: new ApprovalOptions
        {
            Window = TimeSpan.FromHours(72), GrantTtl = TimeSpan.FromMinutes(10), ActionLease = TimeSpan.FromMinutes(2),
            MaxReconciliationAttempts = 3, CreateServiceRequestTimeout = TimeSpan.FromSeconds(15), CallerSecret = "s",
        });
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>>(_ => throw new HttpRequestException("boom"));

        await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // primary attempt -> OutcomeUnknown
        var afterAttempt1 = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // reconciliation attempt #1
        var afterAttempt2 = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // reconciliation attempt #2
        var afterAttempt3 = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None); // reconciliation attempt #3 -> cap reached

        afterAttempt1.Should().Be(AssessmentExecutionOutcome.OutcomeUnknown);
        afterAttempt2.Should().Be(AssessmentExecutionOutcome.OutcomeUnknown);
        afterAttempt3.Should().Be(AssessmentExecutionOutcome.NeedsAttention);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.NeedsAttention);
        run.FailureCode.Should().Be("sr-create-unresolved");
    }

    [Fact]
    public async Task NoActiveGrantYet_LeavesTheRunUntouched()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        // Owner has not approved yet — no grant exists.

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Skipped);
        harness.ServiceRequestRemoteCall.ReceivedCalls().Should().BeEmpty();
    }

    private sealed class NoOpQueue : IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
