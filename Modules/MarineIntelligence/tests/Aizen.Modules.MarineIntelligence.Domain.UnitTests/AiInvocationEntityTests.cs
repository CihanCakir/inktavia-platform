using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Usage;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Domain.UnitTests;

public sealed class AiInvocationEntityTests
{
    private static readonly DateTime Started = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private static AiInvocationRecord Record(
        DateTime? started = null, string? errorCode = null, AiUsageScope? scope = null) => new(
        Guid.Parse("6f0c2d5e-1111-4a6b-9c1d-000000000001"),
        AiOperationKind.Chat,
        "anthropic",
        "claude-haiku-5-5",
        "mi.assessment",
        3,
        scope ?? new AiUsageScope(42, "run-17", "mi.assessment"),
        "trace-abc",
        started ?? Started,
        TimeSpan.FromMilliseconds(1234.7),
        1200,
        300,
        0.000270m,
        "anthropic-2026-11-25",
        AiInvocationOutcome.Succeeded,
        errorCode);

    [Fact]
    public void Copies_every_field_of_the_record()
    {
        var entity = AiInvocationEntity.Create(Record());

        entity.InvocationId.Should().Be(Guid.Parse("6f0c2d5e-1111-4a6b-9c1d-000000000001"));
        entity.Operation.Should().Be(AiOperationKind.Chat);
        entity.Provider.Should().Be("anthropic");
        entity.ModelId.Should().Be("claude-haiku-5-5");
        entity.PromptId.Should().Be("mi.assessment");
        entity.PromptVersion.Should().Be(3);
        entity.UserId.Should().Be(42);
        entity.RunId.Should().Be("run-17");
        entity.Feature.Should().Be("mi.assessment");
        entity.CorrelationId.Should().Be("trace-abc");
        entity.StartedAt.Should().Be(Started);
        entity.DurationMs.Should().Be(1234);
        entity.InputTokens.Should().Be(1200);
        entity.OutputTokens.Should().Be(300);
        entity.CostUsd.Should().Be(0.000270m);
        entity.PricingVersion.Should().Be("anthropic-2026-11-25");
        entity.Outcome.Should().Be(AiInvocationOutcome.Succeeded);
        entity.ErrorCode.Should().BeNull();
        entity.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Start_time_is_stored_as_utc()
    {
        var unspecified = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Unspecified);
        var local = new DateTime(2026, 12, 1, 13, 0, 0, DateTimeKind.Local);

        AiInvocationEntity.Create(Record(unspecified)).StartedAt.Kind.Should().Be(DateTimeKind.Utc);
        AiInvocationEntity.Create(Record(local)).StartedAt.Should().Be(local.ToUniversalTime());
    }

    [Fact]
    public void Oversized_attribution_is_cut_instead_of_failing()
    {
        var entity = AiInvocationEntity.Create(Record(
            errorCode: new string('E', 300), scope: new AiUsageScope(1, new string('r', 200), new string('f', 200))));

        entity.ErrorCode.Should().HaveLength(AiInvocationEntity.ErrorCodeMaxLength);
        entity.RunId.Should().HaveLength(AiInvocationEntity.RunIdMaxLength);
        entity.Feature.Should().HaveLength(AiInvocationEntity.FeatureMaxLength);
    }

    [Fact]
    public void Missing_id_or_unknown_enum_is_rejected()
    {
        var noId = () => AiInvocationEntity.Create(Record() with { Id = Guid.Empty });
        var badOutcome = () => AiInvocationEntity.Create(Record() with { Outcome = (AiInvocationOutcome)99 });

        noId.Should().Throw<ArgumentException>();
        badOutcome.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Ledger_rows_are_closed_to_generic_message_bus_sync()
        => Aizen.Core.Domain.MessagebusSyncPolicy.IsGenericSyncBlocked(typeof(AiInvocationEntity)).Should().BeTrue();
}
