using System.Text.Json;
using Aizen.Core.AI.Privacy;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.StartAssessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Consent.SetAiConsent;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>Decision 8: owner text is redacted before storage AND before the model sees it. Stored text is the
/// redacted text only; raw text is never persisted.</summary>
public sealed class RedactionTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";
    private const string Phone = "+905551234567";
    private const string Email = "owner@example.com";
    private const string Iban = "TR330006100519786457841326";

    [Fact]
    public async Task StartAssessment_RedactsBeforeStorage_RawPiiNeverPersisted()
    {
        var harness = new AssessmentExecutorHarness();
        var handler = new StartAssessmentCommandHandler(
            harness.RunRepository, harness.Db, new RegexSensitiveDataRedactor(), new NoOpQueue(),
            Options.Create(harness.Options));

        var ownerText = $"Engine problem, call me on {Phone} or email {Email}, my IBAN is {Iban} for the refund.";
        var result = await handler.Handle(new StartAssessmentCommand(OwnerUserId, VesselId, ownerText, "en"), CancellationToken.None);
        await harness.Db.SaveChangesAsync(); // the real pipeline's auto-save decorator does this; calling Handle() directly does not.

        var input = await harness.Db.AgentRunInputs.AsNoTracking().FirstAsync(x => x.AgentRunId == result!.RunId);
        input.ProblemTextRedacted.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);
    }

    [Fact]
    public async Task Executor_NeverSendsRawPii_ToTheModel_AndNeverPersistsIt()
    {
        var harness = new AssessmentExecutorHarness();
        var redactor = new RegexSensitiveDataRedactor();
        var redactedText = redactor.Redact(
            $"Engine problem, call {Phone}, email {Email}, IBAN {Iban}.").Text;

        var run = Domain.Entities.Runs.AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = Domain.Entities.Runs.AgentRunInputEntity.Create(run.Id, "en", redactedText);
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        // Consent granted so an example is also written — the example must be PII-free too.
        var consent = AiTrainingConsentEntity.CreateUngranted(OwnerUserId);
        consent.Grant("ai-training-v1", DateTime.UtcNow);
        await harness.Db.AiTrainingConsents.AddAsync(consent);
        await harness.Db.SaveChangesAsync();

        var output = new AssessmentOutput(
            "en", AssessmentOutputStatus.Assessment, null, "Summary", "ENGINE_MAINTENANCE", "Normal",
            new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
            new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
            new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5);
        harness.ChatClient.EnqueueText(JsonSerializer.Serialize(output, WireOptions));

        var outcome = await harness.Executor.ExecuteAsync(run.Id, ExecutorId, CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);

        var sentText = string.Concat(harness.ChatClient.ReceivedMessages[0].SelectMany(m => m.Contents.OfType<TextContent>().Select(t => t.Text)));
        sentText.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);

        var assessment = harness.Db.Assessments.Single(a => a.RunId == run.Id);
        assessment.ProblemTextRedacted.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);
        assessment.OutputJson.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);

        var example = harness.Db.AssessmentExamples.Single(e => e.AssessmentId == assessment.Id);
        example.ProblemTextRedacted.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);
        example.ModelOutputJson.Should().NotContain(Phone).And.NotContain(Email).And.NotContain(Iban);
    }

    private sealed class NoOpQueue : IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
