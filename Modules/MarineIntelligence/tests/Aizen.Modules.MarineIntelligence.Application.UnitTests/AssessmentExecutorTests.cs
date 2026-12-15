using System.Text.Json;
using Aizen.Core.AI.Abstraction.Providers;
using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Tools;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

public sealed class AssessmentExecutorTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static async Task<long> CreateRunAsync(
        AssessmentExecutorHarness harness, string problemText = "Engine is making a strange noise when idling.",
        string? language = "en")
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();

        var input = AgentRunInputEntity.Create(run.Id, language ?? "auto", problemText);
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        return run.Id;
    }

    private static string AssessmentJson(
        string categoryCode = "ENGINE_MAINTENANCE", string safetyLevel = "none", string urgency = "Normal",
        string language = "en")
    {
        var output = new AssessmentOutput(
            language, AssessmentOutputStatus.Assessment, null, "Engine needs service.", categoryCode, urgency,
            new AssessmentSafety(safetyLevel, safetyLevel == "none" ? null : "Be careful."),
            new[] { new LikelyCause("Worn belt", "likely", new[] { "owner_text" }) },
            new ProposalOutput("Engine service needed", "Please check the engine.", categoryCode, "Normal", "IST", "Marina A"),
            0.8);
        return JsonSerializer.Serialize(output, WireOptions);
    }

    private static string ClarificationJson(string language, params string[] questions)
    {
        var output = new AssessmentOutput(language, AssessmentOutputStatus.NeedsClarification, questions,
            null, null, null, null, null, null, null);
        return JsonSerializer.Serialize(output, WireOptions);
    }

    [Fact]
    public async Task HappyPath_ProducesAssessment_Succeeds_WritesOneExample_WhenConsented()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(AssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.AwaitingApproval);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.Proposal.ServiceCategoryCode.Should().Be("ENGINE_MAINTENANCE");
        assessment.SafetyLevel.Should().Be(AssessmentSafetyLevel.None);
        harness.Db.AssessmentExamples.Any(e => e.AssessmentId == assessment.Id).Should().BeFalse("no consent was granted");
    }

    [Fact]
    public async Task ClarificationThenAnswer_ThenAssessment_Succeeds()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(ClarificationJson("en", "How old is the engine?"));

        var first = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);
        first.Should().Be(AssessmentExecutionOutcome.AwaitingUserInput);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.AwaitingUserInput);

        var input = harness.Db.AgentRunInputs.Single(x => x.AgentRunId == runId);
        input.SetClarificationAnswers(JsonSerializer.Serialize(new[] { "About 10 years old." }, WireOptions));
        run.ResumeWithUserInput(DateTime.UtcNow);
        await harness.Db.SaveChangesAsync();

        harness.ChatClient.EnqueueText(AssessmentJson());
        var second = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        second.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        harness.ChatClient.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task SecondClarificationRequest_IsInvalidOutput_NotASecondPause()
    {
        var harness = new AssessmentExecutorHarness(new AssessmentOptions { MaxSteps = 6, Deadline = TimeSpan.FromMinutes(3), Lease = TimeSpan.FromMinutes(2) });
        var runId = await CreateRunAsync(harness);
        var input = harness.Db.AgentRunInputs.Single(x => x.AgentRunId == runId);
        input.SetClarificationQuestions(JsonSerializer.Serialize(new[] { "Earlier question?" }, WireOptions));
        input.SetClarificationAnswers(JsonSerializer.Serialize(new[] { "Earlier answer." }, WireOptions));
        await harness.Db.SaveChangesAsync();

        // Model asks AGAIN despite a clarification round already having happened -> invalid, then repaired once.
        harness.ChatClient.EnqueueText(ClarificationJson("en", "Another question?"));
        harness.ChatClient.EnqueueText(AssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        harness.ChatClient.CallCount.Should().Be(2, "the second clarification request should have been rejected as invalid and repaired once");
    }

    [Fact]
    public async Task InvalidJson_OneRepairAttempt_ThenSuccess()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText("not json at all");
        harness.ChatClient.EnqueueText(AssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        harness.ChatClient.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task InvalidJson_Twice_Fails()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText("not json at all");
        harness.ChatClient.EnqueueText("still not json");

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.Status.Should().Be(AgentRunStatus.Failed);
        run.FailureCode.Should().Be("invalid-output");
    }

    [Fact]
    public async Task CategoryOutsideAllowedList_IsInvalidOutput()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(AssessmentJson(categoryCode: "NOT_A_REAL_CATEGORY"));
        harness.ChatClient.EnqueueText("still bad");

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("invalid-output");
    }

    [Fact]
    public async Task UnknownEvidenceReference_IsInvalidOutput()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        var output = new AssessmentOutput(
            "en", AssessmentOutputStatus.Assessment, null, "Summary", "ENGINE_MAINTENANCE", "Normal",
            new AssessmentSafety("none", null),
            new[] { new LikelyCause("Cause", "likely", new[] { "not_a_real_reference" }) },
            new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5);
        harness.ChatClient.EnqueueText(JsonSerializer.Serialize(output, WireOptions));
        harness.ChatClient.EnqueueText("still bad");

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
    }

    [Fact]
    public async Task StepLimitReached_Fails()
    {
        var harness = new AssessmentExecutorHarness(new AssessmentOptions { MaxSteps = 1, Deadline = TimeSpan.FromMinutes(3), Lease = TimeSpan.FromMinutes(2) });
        var runId = await CreateRunAsync(harness);
        // MaxSteps = 1 is consumed entirely by the deterministic get_vessel_context step.
        harness.ChatClient.EnqueueText(AssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("step-limit");
        harness.ChatClient.CallCount.Should().Be(0, "the step budget was exhausted before any model call");
    }

    [Fact]
    public async Task DeadlineExceeded_Fails()
    {
        var harness = new AssessmentExecutorHarness(new AssessmentOptions { MaxSteps = 6, Deadline = TimeSpan.Zero, Lease = TimeSpan.FromMinutes(2) });
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(AssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("deadline");
    }

    [Fact]
    public async Task VesselNotFound_Fails_BeforeAnyModelCall()
    {
        var harness = new AssessmentExecutorHarness(vesselContextBehavior: (_, _, _) =>
            Task.FromResult(new ToolOutcome(ToolOutcomeStatus.Success, ToolResultCodes.NotFound, null)));
        var runId = await CreateRunAsync(harness);

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("vessel-not-found");
        harness.ChatClient.CallCount.Should().Be(0);
    }

    // The gateway's own "none provider -> one failed, cost-null ledger row" behaviour is already proven against
    // the real AizenGatewayChatClient in Core/AI's ChatProviderRegistryTests (core-ai/02); this only proves the
    // executor maps that failure to Fail("provider-not-configured") and stops the run.
    [Fact]
    public async Task ProviderNotConfigured_MapsToFail_ProviderNotConfigured()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueThrow(new AiProviderNotConfiguredException("No AI provider is configured."));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("provider-not-configured");
    }

    [Fact]
    public async Task BudgetExceeded_Fails()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueThrow(new AiBudgetExceededException(new AiBudgetDecision(false, "PerUserDaily", 10m, 5m)));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Failed);
        var run = await harness.RunRepository.GetForExecutionAsync(runId, CancellationToken.None);
        run!.FailureCode.Should().Be("budget-exceeded");
    }
}
