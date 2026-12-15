using System.Text.Json;
using Aizen.Modules.MarineIntelligence.Application.Assessment;
using Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>Decision 2: a run whose lease expired is picked up again by the recovery sweep
/// (<c>IAgentRunRepository.GetRecoverableIdsAsync</c>); a run another executor still actively leases is not
/// touched.</summary>
public sealed class LeaseRecoveryTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerOptions.Web);
    private const long OwnerUserId = 42;
    private const long VesselId = 1;

    private static string ValidAssessmentJson() => JsonSerializer.Serialize(new AssessmentOutput(
        "en", AssessmentOutputStatus.Assessment, null, "Summary", "ENGINE_MAINTENANCE", "Normal",
        new AssessmentSafety(AssessmentSafetyLevelCode.None, null),
        new[] { new LikelyCause("Cause", "likely", new[] { "owner_text" }) },
        new ProposalOutput("Title", "Desc", "ENGINE_MAINTENANCE", "Normal", null, null), 0.5), WireOptions);

    [Fact]
    public async Task ExpiredLease_IsRecoverable_AndASecondExecutorCanResumeIt()
    {
        var harness = new AssessmentExecutorHarness();
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Noisy engine.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        // Executor A takes a lease that is already expired by the time anyone looks again — started recently
        // enough that the run's own 3-minute deadline (measured from StartedAt, untouched by lease recovery)
        // is nowhere close to tripping.
        run.Start("executor-A", DateTime.UtcNow.AddSeconds(-2), TimeSpan.FromMilliseconds(1));
        await harness.Db.SaveChangesAsync();

        var recoverable = await harness.RunRepository.GetRecoverableIdsAsync(DateTime.UtcNow, 50, CancellationToken.None);
        recoverable.Should().Contain(run.Id, "the sweep must find a run whose lease has expired");

        harness.ChatClient.EnqueueText(ValidAssessmentJson());
        var outcome = await harness.Executor.ExecuteAsync(run.Id, "executor-B", CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.AwaitingApproval, "a second executor must be able to take over an expired lease");
    }

    [Fact]
    public async Task ActiveLease_IsNotRecoverable_AndAnotherExecutorDoesNotTouchIt()
    {
        var harness = new AssessmentExecutorHarness();
        var run = AgentRunEntity.Create(OwnerUserId, VesselId, harness.Options.MaxSteps);
        await harness.RunRepository.AddAsync(run, CancellationToken.None);
        await harness.Db.SaveChangesAsync();
        var input = AgentRunInputEntity.Create(run.Id, "en", "Noisy engine.");
        await harness.Db.AgentRunInputs.AddAsync(input);
        await harness.Db.SaveChangesAsync();

        run.Start("executor-A", DateTime.UtcNow, TimeSpan.FromMinutes(10)); // still well within its lease
        await harness.Db.SaveChangesAsync();

        var recoverable = await harness.RunRepository.GetRecoverableIdsAsync(DateTime.UtcNow, 50, CancellationToken.None);
        recoverable.Should().NotContain(run.Id, "the sweep must not disturb a run another executor actively leases");

        var outcome = await harness.Executor.ExecuteAsync(run.Id, "executor-B", CancellationToken.None);

        outcome.Should().Be(AssessmentExecutionOutcome.Skipped);
        var reloaded = await harness.RunRepository.GetForExecutionAsync(run.Id, CancellationToken.None);
        reloaded!.LeaseOwner.Should().Be("executor-A", "executor-B must never have taken the lease");
        harness.ChatClient.CallCount.Should().Be(0);
    }
}
