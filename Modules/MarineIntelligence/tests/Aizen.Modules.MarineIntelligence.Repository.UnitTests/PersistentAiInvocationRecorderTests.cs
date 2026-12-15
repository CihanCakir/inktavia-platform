using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Modules.MarineIntelligence.Repository;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Aizen.Modules.MarineIntelligence.Repository.Usage;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.MarineIntelligence.Repository.UnitTests;

public sealed class PersistentAiInvocationRecorderTests
{
    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly ListLogger<PersistentAiInvocationRecorder> _logger = new();

    private ServiceProvider Services(bool withDbContext = true)
    {
        var services = new ServiceCollection();
        if (withDbContext)
            services.AddDbContext<MarineIntelligenceDbContext>(o => o.UseInMemoryDatabase(_database));
        return services.BuildServiceProvider();
    }

    private static AiInvocationRecord Record(AiInvocationOutcome outcome, Guid? id = null, string? runId = "run-1") => new(
        id ?? Guid.NewGuid(), AiOperationKind.Chat, "provider", "model", "mi.answer", 1, new AiUsageScope(42, runId, "mi.answer"),
        null, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), TimeSpan.FromSeconds(1),
        outcome == AiInvocationOutcome.Succeeded ? 100 : null, outcome == AiInvocationOutcome.Succeeded ? 20 : null,
        outcome == AiInvocationOutcome.Succeeded ? 0.0001m : null, null, outcome, outcome == AiInvocationOutcome.Succeeded ? null : "code");

    [Fact]
    public async Task Writes_one_row_per_call_whatever_the_outcome()
    {
        await using var provider = Services();
        var recorder = new PersistentAiInvocationRecorder(provider.GetRequiredService<IServiceScopeFactory>(), _logger);

        foreach (var outcome in Enum.GetValues<AiInvocationOutcome>())
            await recorder.RecordAsync(Record(outcome), default);

        await using var scope = provider.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<MarineIntelligenceDbContext>().AiInvocations.ToListAsync();
        rows.Select(r => r.Outcome).Should().BeEquivalentTo(Enum.GetValues<AiInvocationOutcome>());
        rows.Should().OnlyContain(r => r.RunId == "run-1" && r.UserId == 42);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task The_same_record_is_stored_once()
    {
        await using var provider = Services();
        var recorder = new PersistentAiInvocationRecorder(provider.GetRequiredService<IServiceScopeFactory>(), _logger);
        var record = Record(AiInvocationOutcome.Succeeded);

        await recorder.RecordAsync(record, default);
        await recorder.RecordAsync(record, default);

        await using var scope = provider.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<MarineIntelligenceDbContext>().AiInvocations.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_storage_failure_is_logged_and_never_thrown()
    {
        await using var provider = Services(withDbContext: false);
        var recorder = new PersistentAiInvocationRecorder(provider.GetRequiredService<IServiceScopeFactory>(), _logger);

        var act = () => recorder.RecordAsync(Record(AiInvocationOutcome.Failed), default);

        await act.Should().NotThrowAsync();
        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task An_invalid_record_is_logged_and_never_thrown()
    {
        await using var provider = Services();
        var recorder = new PersistentAiInvocationRecorder(provider.GetRequiredService<IServiceScopeFactory>(), _logger);

        await recorder.RecordAsync(Record(AiInvocationOutcome.Succeeded, Guid.Empty), default);

        _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public void Repository_registration_replaces_the_log_only_recorder()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAiInvocationRecorder, FakeRecorder>(); // what AddAizenAI registers first, via TryAdd

        services.AddMarineIntelligenceRepository(new ConfigurationBuilder().Build());

        services.Where(d => d.ServiceType == typeof(IAiInvocationRecorder)).Should().ContainSingle()
            .Which.ImplementationType.Should().Be(typeof(PersistentAiInvocationRecorder));
    }

    private sealed class FakeRecorder : IAiInvocationRecorder
    {
        public Task RecordAsync(AiInvocationRecord record, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
