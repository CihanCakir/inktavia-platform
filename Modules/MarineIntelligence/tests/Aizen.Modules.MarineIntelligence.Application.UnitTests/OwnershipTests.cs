using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.AnswerClarification;
using Aizen.Modules.MarineIntelligence.Application.Commands.Assessment.EditProposal;
using Aizen.Modules.MarineIntelligence.Application.Query.Assessment.GetAssessment;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>Another owner's run id and a non-existent run id must be indistinguishable — both 404 (null from
/// the handler; the controller maps null to NotFound()).</summary>
public sealed class OwnershipTests
{
    private const long OwnerUserId = 42;
    private const long OtherOwnerUserId = 99;
    private const long VesselId = 1;
    private const long NonExistentRunId = 999_999;

    private static async Task<long> CreateRunAsync(AssessmentExecutorHarness harness)
    {
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        return run.Id;
    }

    [Fact]
    public async Task GetAssessmentQuery_AnotherOwnersRun_And_NonExistentRun_BothReturnNull()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        var handler = new GetAssessmentQueryHandler(harness.RunRepository, harness.Db);

        var notOwned = await handler.Handle(new GetAssessmentQuery(OtherOwnerUserId, runId), CancellationToken.None);
        var notExisting = await handler.Handle(new GetAssessmentQuery(OwnerUserId, NonExistentRunId), CancellationToken.None);
        var owned = await handler.Handle(new GetAssessmentQuery(OwnerUserId, runId), CancellationToken.None);

        notOwned.Should().BeNull();
        notExisting.Should().BeNull();
        owned.Should().NotBeNull();
    }

    /// <summary>bff-marine-mobile/01 follow-up: the module's own response is the only place the BFF can learn a
    /// run's vessel id and true creation time — both must come through untouched.</summary>
    [Fact]
    public async Task GetAssessmentQuery_IncludesVesselIdAndCreatedAtUtc_FromTheRun()
    {
        var harness = new AssessmentExecutorHarness();
        var beforeCreate = DateTime.UtcNow;
        var runId = await CreateRunAsync(harness);
        var afterCreate = DateTime.UtcNow;
        var handler = new GetAssessmentQueryHandler(harness.RunRepository, harness.Db);

        var result = await handler.Handle(new GetAssessmentQuery(OwnerUserId, runId), CancellationToken.None);

        result!.VesselId.Should().Be(VesselId);
        result.CreatedAtUtc.Should().BeOnOrAfter(beforeCreate).And.BeOnOrBefore(afterCreate);
    }

    [Fact]
    public async Task AnswerClarificationCommand_AnotherOwnersRun_And_NonExistentRun_BothReturnNull()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        var handler = new AnswerClarificationCommandHandler(
            harness.RunRepository, harness.Db, new Aizen.Core.AI.Privacy.RegexSensitiveDataRedactor(),
            new NoOpQueue(), TimeProvider.System);

        var notOwned = await handler.Handle(new AnswerClarificationCommand(OtherOwnerUserId, runId, new[] { "answer" }), CancellationToken.None);
        var notExisting = await handler.Handle(new AnswerClarificationCommand(OwnerUserId, NonExistentRunId, new[] { "answer" }), CancellationToken.None);

        notOwned.Should().BeNull();
        notExisting.Should().BeNull();
    }

    [Fact]
    public async Task EditProposalCommand_AnotherOwnersRun_And_NonExistentRun_BothReturnNull()
    {
        var harness = new AssessmentExecutorHarness();
        var runId = await CreateRunAsync(harness);
        var handler = new EditProposalCommandHandler(harness.RunRepository, harness.Db, TimeProvider.System);

        var notOwned = await handler.Handle(
            new EditProposalCommand(OtherOwnerUserId, runId, "Title", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None);
        var notExisting = await handler.Handle(
            new EditProposalCommand(OwnerUserId, NonExistentRunId, "Title", null, "ENGINE_MAINTENANCE", "Normal", null, null),
            CancellationToken.None);

        notOwned.Should().BeNull();
        notExisting.Should().BeNull();
    }

    private sealed class NoOpQueue : IAssessmentRunQueue
    {
        public void Enqueue(long runId)
        {
        }
    }
}
