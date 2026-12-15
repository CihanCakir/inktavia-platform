using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>Decision 7: a configured danger keyword in the owner's text forces the stored safety level to
/// Danger and the server-side safety text, even when the model itself says "none".</summary>
public sealed class SafetyOverrideTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static SafetyOptions BuildSafetyOptions() => new()
    {
        Text = new() { ["en"] = "Call the coast guard now.", ["tr"] = "Hemen sahil güvenliğini ara.", ["ar"] = "اتصل بخفر السواحل الآن." },
        Keywords = new()
        {
            ["en"] = new() { "fire", "smoke" },
            ["tr"] = new() { "yangın", "duman" },
            ["ar"] = new() { "حريق", "دخان" },
        },
    };

    private static async Task<(AssessmentExecutorHarness Harness, long RunId)> SetUpAsync(string language, string ownerText)
    {
        var harness = new AssessmentExecutorHarness();
        harness.SafetyOptionsMonitor.CurrentValue = BuildSafetyOptions();

        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, language, ownerText);
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        return (harness, run.Id);
    }

    private static string ModelSaysNone(string language)
    {
        var output = new AssessmentOutput(
            language, AssessmentOutputStatus.Assessment, null, "Routine check.", "ENGINE_MAINTENANCE", "Normal",
            new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
            new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
            new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5);
        return JsonSerializer.Serialize(output, WireOptions);
    }

    [Theory]
    [InlineData("en", "There is a fire in the engine room!")]
    [InlineData("tr", "Motor dairesinde yangın var!")]
    [InlineData("ar", "هناك حريق في غرفة المحرك!")]
    public async Task DangerKeyword_ForcesDanger_EvenWhenModelSaysNone(string language, string ownerText)
    {
        var (harness, runId) = await SetUpAsync(language, ownerText);
        harness.ChatClient.EnqueueText(ModelSaysNone(language));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.SafetyLevel.Should().Be(AssessmentSafetyLevel.Danger);

        var output = JsonSerializer.Deserialize<AssessmentOutput>(assessment.OutputJson, WireOptions)!;
        output.Safety!.Level.Should().Be(AssessmentSafetyLevelCode.Danger);
        output.Safety.Advice.Should().Be(harness.SafetyOptionsMonitor.CurrentValue.Text[language]);
    }

    [Fact]
    public async Task NoKeyword_ModelSaysNone_StaysNone()
    {
        var (harness, runId) = await SetUpAsync("en", "The hull needs a routine clean.");
        harness.ChatClient.EnqueueText(ModelSaysNone("en"));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.SafetyLevel.Should().Be(AssessmentSafetyLevel.None);
    }

    [Fact]
    public async Task UrgencyEmergency_ForcesDanger_EvenWithoutAKeyword()
    {
        var (harness, runId) = await SetUpAsync("en", "The boat seems to be sinking fast.");
        var output = new AssessmentOutput(
            "en", AssessmentOutputStatus.Assessment, null, "Sinking.", "ENGINE_MAINTENANCE", "Emergency",
            new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
            new[] { new LikelyCause("Hull breach", "likely", new[] { "owner_text" }) },
            new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Emergency", null, null), 0.9);
        harness.ChatClient.EnqueueText(JsonSerializer.Serialize(output, WireOptions));

        var outcome = await harness.Executor.ExecuteAsync(runId, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);
        harness.Db.Assessments.Single(a => a.RunId == runId).SafetyLevel.Should().Be(AssessmentSafetyLevel.Danger);
    }
}
