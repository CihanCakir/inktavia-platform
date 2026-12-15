using Aizen.Core.Domain;
using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Aizen.Modules.MarineIntelligence.Repository.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Repository.UnitTests;

public sealed class AgentRunRepositoryTests
{
    private const string Pod = "pod-1";
    private static readonly DateTime T0 = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    private readonly string _database = Guid.NewGuid().ToString();

    [Fact]
    public async Task Owner_gets_the_run_with_its_steps_and_invocations()
    {
        var id = await SaveAsync(StartedRunWithToolCall(ownerUserId: 42));

        await using var db = NewContext();
        var run = await new AgentRunRepository(db).GetForOwnerAsync(id, 42);

        run.Should().NotBeNull();
        run!.Status.Should().Be(AgentRunStatus.Running);
        run.Steps.Should().ContainSingle().Which.ToolInvocation!.ToolName.Should().Be("GetVesselContext");
    }

    [Theory]
    [InlineData(43)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Nobody_else_can_read_the_run(long otherUserId)
    {
        var id = await SaveAsync(StartedRunWithToolCall(ownerUserId: 42));

        await using var db = NewContext();
        var repository = new AgentRunRepository(db);

        (await repository.GetForOwnerAsync(id, otherUserId)).Should().BeNull();
        (await repository.ListForOwnerAsync(otherUserId, 0, 10)).Should().BeEmpty();
    }

    [Fact]
    public async Task List_returns_only_the_owners_runs_newest_first()
    {
        var first = await SaveAsync(AgentRunEntity.Create(42, 7));
        await SaveAsync(AgentRunEntity.Create(43, 8));
        var second = await SaveAsync(AgentRunEntity.Create(42, 9));

        await using var db = NewContext();
        var runs = await new AgentRunRepository(db).ListForOwnerAsync(42, 0, 10);

        runs.Select(r => r.Id).Should().Equal(second, first);
    }

    [Fact]
    public async Task Reloaded_run_continues_where_it_stopped()
    {
        var id = await SaveAsync(StartedRunWithToolCall(ownerUserId: 42));

        await using (var db = NewContext())
        {
            var run = (await new AgentRunRepository(db).GetForExecutionAsync(id))!;
            run.Recover("pod-2", T0.AddMinutes(5), Lease);
            run.BeginModelCall("pod-2", T0.AddMinutes(5));
            await db.SaveChangesAsync();
        }

        await using var verify = NewContext();
        var reloaded = (await new AgentRunRepository(verify).GetForExecutionAsync(id))!;
        reloaded.LeaseOwner.Should().Be("pod-2");
        reloaded.Steps.OrderBy(s => s.Sequence).Select(s => s.Status)
            .Should().Equal(AgentExecutionStatus.Abandoned, AgentExecutionStatus.Started);
    }

    [Fact]
    public async Task Recoverable_runs_are_those_that_need_an_executor()
    {
        var neverStarted = await SaveAsync(AgentRunEntity.Create(42, 7));
        var abandoned = await SaveAsync(StartedRunWithToolCall(42));

        var stillOwned = AgentRunEntity.Create(42, 7);
        stillOwned.Start(Pod, T0.AddMinutes(5), Lease);
        await SaveAsync(stillOwned);

        var waiting = AgentRunEntity.Create(42, 7);
        waiting.Start(Pod, T0, Lease);
        waiting.RequestUserInput(Pod, T0);
        await SaveAsync(waiting);

        var cancelled = AgentRunEntity.Create(42, 7);
        cancelled.Cancel(T0);
        await SaveAsync(cancelled);

        await using var db = NewContext();
        var ids = await new AgentRunRepository(db).GetRecoverableIdsAsync(T0.AddMinutes(5), 50);

        ids.Should().Equal(neverStarted, abandoned);
    }

    [Fact]
    public void Run_row_uses_the_postgres_xmin_concurrency_token()
    {
        using var db = new MarineIntelligenceDbContext(new DbContextOptionsBuilder<MarineIntelligenceDbContext>()
            .UseNpgsql("Host=unused;Database=unused")
            .Options);

        var xmin = db.Model.FindEntityType(typeof(AgentRunEntity))!.FindProperty("xmin");

        xmin.Should().NotBeNull();
        xmin!.IsConcurrencyToken.Should().BeTrue();
    }

    [Theory]
    [InlineData(typeof(AgentRunEntity))]
    [InlineData(typeof(AgentStepEntity))]
    [InlineData(typeof(ToolInvocationEntity))]
    public void Run_entities_are_closed_to_generic_message_bus_sync(Type entityType)
    {
        MessagebusSyncPolicy.IsGenericSyncBlocked(entityType).Should().BeTrue();
    }

    private static AgentRunEntity StartedRunWithToolCall(long ownerUserId)
    {
        var run = AgentRunEntity.Create(ownerUserId, 7);
        run.Start(Pod, T0, Lease);
        run.BeginToolCall(Pod, T0, new AgentToolCall("GetVesselContext", "1", AgentActionLevel.Read, "hash"));
        return run;
    }

    private MarineIntelligenceDbContext NewContext()
        => new(new DbContextOptionsBuilder<MarineIntelligenceDbContext>().UseInMemoryDatabase(_database).Options);

    private async Task<long> SaveAsync(AgentRunEntity run)
    {
        await using var db = NewContext();
        await new AgentRunRepository(db).AddAsync(run);
        await db.SaveChangesAsync();
        return run.Id;
    }
}
