using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>Decision 9: consent gates capture, not service.</summary>
public sealed class ConsentTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static string ValidAssessmentJson() => JsonSerializer.Serialize(new AssessmentOutput(
        "en", AssessmentOutputStatus.Assessment, null, "Summary", "ENGINE_MAINTENANCE", "Normal",
        new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
        new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
        new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5), WireOptions);

    private static async Task<long> CreateRunAsync(AssessmentExecutorHarness harness)
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "The engine is noisy.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();
        return run.Id;
    }

    [Fact]
    public async Task NoConsent_AssessmentSucceeds_ButNoExampleIsWritten()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(ValidAssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        harness.Db.AssessmentExamples.Should().BeEmpty();
    }

    [Fact]
    public async Task Consent_Granted_WritesAnExample_OnTheNextRun()
    {
        var harness = new AssessmentExecutorHarness();
        var consent = AiTrainingConsentEntity.CreateUngranted(OwnerUserId);
        consent.Grant("ai-training-v1", DateTime.UtcNow);
        await harness.Db.AiTrainingConsents.AddAsync(consent);
        await harness.Db.SaveChangesAsync();

        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(ValidAssessmentJson());

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        var example = harness.Db.AssessmentExamples.Should().ContainSingle().Subject;
        example.AssessmentId.Should().Be(assessment.Id);
        example.ConsentTextVersion.Should().Be("ai-training-v1");
        example.LabelStatus.Should().Be(AssessmentExampleLabelStatus.Raw);
    }

    [Fact]
    public async Task RevokeConsent_WithdrawsAllOfThisOwnersExamples_TextCleared()
    {
        var harness = new AssessmentExecutorHarness();
        var consent = AiTrainingConsentEntity.CreateUngranted(OwnerUserId);
        consent.Grant("ai-training-v1", DateTime.UtcNow);
        await harness.Db.AiTrainingConsents.AddAsync(consent);
        await harness.Db.SaveChangesAsync();

        var runId = await CreateRunAsync(harness);
        harness.ChatClient.EnqueueText(ValidAssessmentJson());
        await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);
        harness.Db.AssessmentExamples.Should().ContainSingle();

        var handler = new SetAiConsentCommandHandler(harness.Db, TimeProvider.System);
        await handler.Handle(new SetAiConsentCommand(OwnerUserId, granted: false, consentTextVersion: null), CancellationToken.None);
        await harness.Db.SaveChangesAsync();

        var example = harness.Db.AssessmentExamples.Single();
        example.LabelStatus.Should().Be(AssessmentExampleLabelStatus.Withdrawn);
        example.ProblemTextRedacted.Should().BeEmpty();
        example.VesselContextJson.Should().Be("{}");
        example.ModelOutputJson.Should().Be("{}");

        var reloadedConsent = harness.Db.AiTrainingConsents.Single(c => c.UserId == OwnerUserId);
        reloadedConsent.Granted.Should().BeFalse();
        reloadedConsent.RevokedAtUtc.Should().NotBeNull();
    }

    [Theory]
    [InlineData(AssessmentExampleLabelStatus.Eval, AssessmentExampleLabelStatus.Train)]
    [InlineData(AssessmentExampleLabelStatus.Train, AssessmentExampleLabelStatus.Eval)]
    public void EvalTrainTransition_IsRejected(AssessmentExampleLabelStatus from, AssessmentExampleLabelStatus to)
    {
        var example = AssessmentExampleEntity.Create(
            1, OwnerUserId, "en", AssessmentExampleChannel.Text, "text", "{}", "{}", "model", 1, "v1", DateTime.UtcNow);
        example.SetLabelStatus(from);

        var act = () => example.SetLabelStatus(to);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void NonEvalTrainTransitions_AreAllowed()
    {
        var example = AssessmentExampleEntity.Create(
            1, OwnerUserId, "en", AssessmentExampleChannel.Text, "text", "{}", "{}", "model", 1, "v1", DateTime.UtcNow);

        var act = () => example.SetLabelStatus(AssessmentExampleLabelStatus.Reviewed);

        act.Should().NotThrow();
        example.LabelStatus.Should().Be(AssessmentExampleLabelStatus.Reviewed);
    }
}
