using System.Net;
using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Abstraction.RemoteCall.Responses;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Approval.ApproveProposal;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Refit;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// marine-intelligence/05 decision 4: <c>create_service_request</c> is never model-facing, never model-
/// triggered, and only ever runs from a hash-verified grant.
/// </summary>
public sealed class ToolGatewayApprovedPathTests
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

    private static async Task ApproveAsync(AssessmentExecutorHarness harness, long runId)
    {
        var handler = new ApproveProposalCommandHandler(
            harness.RunRepository, harness.Db, new NoOpQueue(), harness.ApprovalOptions.ToOptionsWrapper(), TimeProvider.System);
        await handler.Handle(new ApproveProposalCommand(OwnerUserId, runId, 1), CancellationToken.None);
    }

    [Fact]
    public void Declarations_NeverInclude_CreateServiceRequest_EvenIfMisconfiguredIntoTheEnabledList()
    {
        // The two-layer defence (decision 4): even an operator mistake that lists create_service_request in
        // MarineIntelligence:Tools:Enabled must not expose it to the model — GetDeclarations() hard-filters by
        // level regardless. TryGetEnabledTool must still find it, though: that is what lets InvokeAsync's own
        // level check reject-and-audit a model-requested call for it (the second test below).
        var vesselTool = new FakeAgentTool { Name = "get_vessel_context", Level = AgentActionLevel.Read, ArgumentsType = typeof(GetVesselContextArgs) };
        var createTool = new FakeAgentTool { Name = "create_service_request", Level = AgentActionLevel.ExecuteLow, ArgumentsType = typeof(CreateServiceRequestArgs) };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MarineIntelligence:Tools:Enabled:0"] = "get_vessel_context",
            ["MarineIntelligence:Tools:Enabled:1"] = "create_service_request",
        }).Build();
        var registry = new ToolRegistry(new IAgentTool[] { vesselTool, createTool }, configuration);

        var declarations = registry.GetDeclarations();

        declarations.Select(d => d.Name).Should().Contain("get_vessel_context").And.NotContain("create_service_request");
        registry.TryGetEnabledTool("create_service_request", out _).Should()
            .BeTrue("the config-driven lookup must still find it, so the gateway's own level check can reject and audit the attempt");
    }

    [Fact]
    public async Task ModelRequestedCreateServiceRequest_IsRejectedByGateway_AuditedAsApprovalRequired_NeverExecuted()
    {
        // create_service_request misconfigured into the enabled list (the scenario the two-layer defence in
        // ToolRegistry guards against) — even then, InvokeAsync's own level check rejects and audits it,
        // and the real tool (wired to the remote-call substitute below) is never actually invoked.
        var harness = new AssessmentExecutorHarness();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MarineIntelligence:Tools:Enabled:0"] = "get_vessel_context",
            ["MarineIntelligence:Tools:Enabled:1"] = "create_service_request",
        }).Build();
        var registry = new ToolRegistry(new IAgentTool[] { harness.VesselContextTool, harness.CreateServiceRequestTool }, configuration);
        var gateway = new Aizen.Modules.MarineIntelligence.Application.Tools.ToolGateway(
            harness.RunRepository, registry, harness.Db,
            new Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes.RealDbUnitOfWork(harness.Db), TimeProvider.System);

        var runningRun = AgentRunEntity.Create(OwnerUserId, VesselId);
        await harness.RunRepository.AddAsync(runningRun, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        runningRun.Start(ExecutorId, DateTime.UtcNow, TimeSpan.FromMinutes(10));
        await harness.Db.SaveChangesAsync();

        var argsJson = JsonSerializer.Serialize(new
        {
            ownerUserId = OwnerUserId, vesselId = VesselId, serviceCategoryCode = "ENGINE_MAINTENANCE",
            title = "x", priority = "Normal", idempotencyKey = Guid.NewGuid(), sourceRunId = runningRun.Id,
        }, WireOptions);

        var outcome = await gateway.InvokeAsync(
            runningRun.Id, ExecutorId, "create_service_request", argsJson, CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(ToolResultCodes.ApprovalRequired);
        await harness.ServiceRequestRemoteCall.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
        runningRun.Steps.Should().ContainSingle("the attempt is audited even though nothing executed");
        runningRun.Steps.Single().ToolInvocation!.ResultCode.Should().Be(ToolResultCodes.ApprovalRequired);
    }

    [Fact]
    public async Task TamperedProposalAfterGrant_IsRejected_GrantMismatch_AndRevokesTheStaleGrant()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);

        // Tamper directly (bypassing EditProposal's own lock check) to prove the gateway's own hash check is an
        // independent backstop, not just relying on the command-level lock.
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.Proposal.GetType()
            .GetMethod("Update", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(assessment.Proposal, new object?[]
            {
                "Tampered title", "Tampered description", "ENGINE_MAINTENANCE", AssessmentPriority.Urgent, null, null,
            });
        await harness.Db.SaveChangesAsync();

        var grant = harness.Db.ApprovalGrants.Single(g => g.RunId == runId);
        var outcome = await harness.Gateway.InvokeApprovedAsync(runId, ExecutorId, grant.Id, TimeSpan.FromMinutes(2), CancellationToken.None);

        outcome.Status.Should().Be(ToolOutcomeStatus.Rejected);
        outcome.ResultCode.Should().Be(ToolResultCodes.GrantMismatch);
        await harness.ServiceRequestRemoteCall.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);

        var reloadedGrant = harness.Db.ApprovalGrants.Single(g => g.Id == grant.Id);
        reloadedGrant.Status.Should().Be(ApprovalGrantStatus.Revoked);

        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.AwaitingApproval, "the run itself never moved — only the stale grant was rejected");
        run.Steps.Should().Contain(s => s.ToolInvocation != null && s.ToolInvocation.ResultCode == ToolResultCodes.GrantMismatch);
    }

    [Fact]
    public async Task ApprovedPath_BuildsArguments_FromTheStoredProposal_NeverFromModelOutput()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateAwaitingApprovalRunAsync(harness);
        await ApproveAsync(harness, runId);
        harness.ServiceRequestRemoteCall
            .CreateAsync(Arg.Any<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ApiResponse<CreateMarineIntelligenceServiceRequestRemoteCallResponse>(
                new HttpResponseMessage(HttpStatusCode.OK),
                new CreateMarineIntelligenceServiceRequestRemoteCallResponse(1, "Open"), new RefitSettings()));

        var grant = harness.Db.ApprovalGrants.Single(g => g.RunId == runId);
        await harness.Gateway.InvokeApprovedAsync(runId, ExecutorId, grant.Id, TimeSpan.FromMinutes(2), CancellationToken.None);

        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        await harness.ServiceRequestRemoteCall.Received(1).CreateAsync(
            Arg.Is<Abstraction.RemoteCall.Requests.CreateMarineIntelligenceServiceRequestRemoteCallRequest>(r =>
                r.OwnerUserId == OwnerUserId && r.VesselId == VesselId &&
                r.Title == assessment.Proposal.Title && r.ServiceCategoryCode == assessment.Proposal.ServiceCategoryCode &&
                r.IdempotencyKey == grant.IdempotencyKey && r.SourceRunId == runId),
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private sealed class NoOpQueue : IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
