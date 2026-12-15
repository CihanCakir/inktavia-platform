using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Assessment;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Consent;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>
/// <see cref="EditProposalCommandHandler"/>/<see cref="EditProposalCommandValidator"/> and the domain method they
/// drive (<see cref="AssessmentEntity.EditProposal"/>): only a succeeded run's proposal may be edited, the
/// original proposal is captured exactly once, a linked training example is kept in sync, and the category/
/// priority are validated against the same closed list the executor itself validates against.
/// </summary>
public sealed class EditProposalTests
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
            new ProposalOutput("Original title", "Original description", categoryCode, "Normal", "IST", "Marina A"),
            0.5),
        WireOptions);

    private static async Task<(AssessmentExecutorHarness Harness, long RunId)> CreateSucceededRunAsync(
        bool withConsent = false, string categoryCode = "ENGINE_MAINTENANCE")
    {
        var harness = new AssessmentExecutorHarness();
        if (withConsent)
        {
            var consent = AiTrainingConsentEntity.CreateUngranted(OwnerUserId);
            consent.Grant("ai-training-v1", DateTime.UtcNow);
            await harness.Db.AiTrainingConsents.AddAsync(consent);
            await harness.Db.SaveChangesAsync();
        }

        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Engine is noisy.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        harness.ChatClient.EnqueueText(ValidAssessmentJson(categoryCode));
        var outcome = await harness.Executor.ExecuteAsync(run.Id, ExecutorId, CancellationToken.None);
        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval);

        return (harness, run.Id);
    }

    [Fact]
    public async Task Edit_OnASucceededRun_UpdatesTheProposalFields()
    {
        var (harness, runId) = await CreateSucceededRunAsync();
        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        var result = await handler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Edited title", "Edited description", "ENGINE_MAINTENANCE",
                "High", "ANT", "Marina B"),
            CancellationToken.None);

        result.Should().NotBeNull();
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        assessment.Proposal.Title.Should().Be("Edited title");
        assessment.Proposal.Description.Should().Be("Edited description");
        assessment.Proposal.Priority.Should().Be(AssessmentPriority.High);
        assessment.Proposal.LocationCityCode.Should().Be("ANT");
        assessment.Proposal.LocationMarinaName.Should().Be("Marina B");
        assessment.ProposalEditedByOwner.Should().BeTrue();
    }

    [Fact]
    public async Task Edit_CapturesTheOriginalProposal_OnlyOnTheFirstEdit()
    {
        var (harness, runId) = await CreateSucceededRunAsync();
        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        await handler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "First edit", null, "ENGINE_MAINTENANCE", "High", null, null),
            CancellationToken.None);
        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        var originalAfterFirstEdit = assessment.OriginalProposalJson;
        originalAfterFirstEdit.Should().NotBeNull();
        originalAfterFirstEdit.Should().Contain("Original title");

        await handler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Second edit", null, "ENGINE_MAINTENANCE", "Urgent", null, null),
            CancellationToken.None);

        assessment.OriginalProposalJson.Should().Be(originalAfterFirstEdit, "the original is captured once, never overwritten by a later edit");
        assessment.Proposal.Title.Should().Be("Second edit");
    }

    [Fact]
    public async Task Edit_WhenATrainingExampleExists_UpdatesItsOwnerEditedProposal()
    {
        var (harness, runId) = await CreateSucceededRunAsync(withConsent: true);
        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        await handler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Owner edited title", "Owner edited description",
                "ENGINE_MAINTENANCE", "Urgent", null, null),
            CancellationToken.None);

        var assessment = harness.Db.Assessments.Single(a => a.RunId == runId);
        var example = harness.Db.AssessmentExamples.Single(e => e.AssessmentId == assessment.Id);
        example.OwnerEditedProposalJson.Should().NotBeNull();
        example.OwnerEditedProposalJson.Should().Contain("Owner edited title");
    }

    [Fact]
    public async Task Edit_WhenNoTrainingExampleExists_DoesNotThrow_AndWritesNoExample()
    {
        var (harness, runId) = await CreateSucceededRunAsync(withConsent: false);
        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        var act = () => handler.Handle(
            new EditProposalCommand(OwnerUserId, runId, "Edited title", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None);

        await act.Should().NotThrowAsync();
        harness.Db.AssessmentExamples.Should().BeEmpty();
    }

    [Fact]
    public async Task Edit_OnARunThatHasNotSucceededYet_ThrowsInvalidAssessmentRunStateException()
    {
        var harness = new AssessmentExecutorHarness();
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Engine is noisy.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        var act = () => handler.Handle(
            new EditProposalCommand(OwnerUserId, run.Id, "Title", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidAssessmentRunStateException>();
    }

    [Theory]
    [InlineData("NOT_A_REAL_CATEGORY", "High")]
    [InlineData("ENGINE_MAINTENANCE", "NotAPriority")]
    public async Task Validator_RejectsAnUnknownCategoryOrPriority(string categoryCode, string priority)
    {
        var categories = new FakeServiceCategoryCatalog();
        var validator = new EditProposalCommandValidator(categories);

        var result = await validator.ValidateAsync(new EditProposalCommand(
            OwnerUserId, 1, "Title", null, categoryCode, priority, null, null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Validator_RejectsATitleLongerThanTheMaximum()
    {
        var categories = new FakeServiceCategoryCatalog();
        var validator = new EditProposalCommandValidator(categories);

        var result = await validator.ValidateAsync(new EditProposalCommand(
            OwnerUserId, 1, new string('x', AssessmentProposal.TitleMaxLength + 1), null,
            "ENGINE_MAINTENANCE", "Normal", null, null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Validator_AcceptsAKnownCategoryAndPriority()
    {
        var categories = new FakeServiceCategoryCatalog();
        var validator = new EditProposalCommandValidator(categories);

        var result = await validator.ValidateAsync(new EditProposalCommand(
            OwnerUserId, 1, "Title", "Description", "ENGINE_MAINTENANCE", "Normal", null, null));

        result.IsValid.Should().BeTrue();
    }
}
