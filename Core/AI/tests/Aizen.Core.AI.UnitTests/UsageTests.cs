using Aizen.Core.AI.Abstraction.Usage;
using Aizen.Core.AI.Usage;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class UsageTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 23, 59, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly ModelPrice Price = new()
    {
        ModelId = "claude-haiku-5-5", InputPerMillionUsd = 0.10m, OutputPerMillionUsd = 0.50m,
        PricingVersion = "anthropic-2026-11-25", Source = "https://platform.claude.com/docs/en/about-claude/models/overview",
    };

    [Fact]
    public void Cost_uses_the_configured_price_and_its_version()
    {
        var calculator = new AiCostCalculator(TestOptions.Create(o => o.Pricing.Add(Price)));

        calculator.Calculate("CLAUDE-HAIKU-5-5", 12_000, 800).Should().Be(new AiCost(0.0016m, "anthropic-2026-11-25"));
    }

    [Theory]
    [InlineData("unknown-model", 10L, 10L)]
    [InlineData("claude-haiku-5-5", null, null)]
    public void Cost_is_unknown_without_price_or_usage(string model, long? input, long? output)
        => new AiCostCalculator(TestOptions.Create(o => o.Pricing.Add(Price))).Calculate(model, input, output).Should().BeNull();

    [Fact]
    public async Task Budget_limits_apply_per_day_user_and_run()
    {
        var clock = new ManualClock();
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), clock, TestOptions.Create(o =>
        {
            o.Budget.DailyLimitUsd = 10m;
            o.Budget.PerUserDailyLimitUsd = 1m;
            o.Budget.PerRunLimitUsd = 0.30m;
        }));
        var alice = new AiUsageScope(UserId: 1, RunId: "run-1");

        (await guard.CheckAsync(alice, default)).Allowed.Should().BeTrue();

        await guard.AddSpendAsync(alice, 0.30m, default);
        var run = await guard.CheckAsync(alice, default);
        run.Should().Be(new AiBudgetDecision(false, "run", 0.30m, 0.30m));

        (await guard.CheckAsync(alice with { RunId = "run-2" }, default)).Allowed.Should().BeTrue();
        await guard.AddSpendAsync(alice with { RunId = "run-2" }, 0.70m, default);
        (await guard.CheckAsync(alice with { RunId = "run-3" }, default)).LimitName.Should().Be("user-daily");
        (await guard.CheckAsync(new AiUsageScope(UserId: 2), default)).Allowed.Should().BeTrue();

        clock.Now = clock.Now.AddMinutes(2); // next UTC day
        (await guard.CheckAsync(alice with { RunId = "run-3" }, default)).Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Global_daily_limit_stops_everyone()
    {
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), new ManualClock(), TestOptions.Create(o => o.Budget.DailyLimitUsd = 1m));

        await guard.AddSpendAsync(new AiUsageScope(UserId: 1), 1m, default);

        (await guard.CheckAsync(new AiUsageScope(UserId: 2), default)).LimitName.Should().Be("daily");
        (await guard.CheckAsync(new AiUsageScope(), default)).Allowed.Should().BeFalse();
    }

    [Fact]
    public async Task No_limits_configured_allows_everything()
    {
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), new ManualClock(), TestOptions.Create());
        await guard.AddSpendAsync(new AiUsageScope(1, "r"), 1_000m, default);
        (await guard.CheckAsync(new AiUsageScope(1, "r"), default)).Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Negative_spend_is_rejected()
    {
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), new ManualClock(), TestOptions.Create());
        var act = () => guard.AddSpendAsync(new AiUsageScope(), -1m, default);
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Monthly_limit_spans_days_and_resets_next_month()
    {
        var clock = new ManualClock { Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero) };
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), clock, TestOptions.Create(o => o.Budget.MonthlyLimitUsd = 5m));

        await guard.AddSpendAsync(new AiUsageScope(), 3m, default);
        clock.Now = clock.Now.AddDays(1); // 31 December, new day, same month
        (await guard.CheckAsync(new AiUsageScope(), default)).Allowed.Should().BeTrue();
        await guard.AddSpendAsync(new AiUsageScope(UserId: 7), 2m, default);
        (await guard.CheckAsync(new AiUsageScope(), default)).Should().Be(new AiBudgetDecision(false, "monthly", 5m, 5m));

        clock.Now = new(2027, 1, 1, 0, 0, 1, TimeSpan.Zero);
        (await guard.CheckAsync(new AiUsageScope(), default)).Allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Warning_is_raised_once_per_limit_when_threshold_is_crossed()
    {
        var guard = new AiBudgetGuard(new InMemoryAiSpendStore(), new ManualClock(), TestOptions.Create(o =>
        {
            o.Budget.DailyLimitUsd = 10m;
            o.Budget.MonthlyLimitUsd = 100m;
        }));

        await guard.AddSpendAsync(new AiUsageScope(), 7.99m, default);
        await guard.CheckAsync(new AiUsageScope(), default);
        guard.WarnedKeys.Should().BeEmpty();

        await guard.AddSpendAsync(new AiUsageScope(), 0.01m, default);
        (await guard.CheckAsync(new AiUsageScope(), default)).Allowed.Should().BeTrue();
        (await guard.CheckAsync(new AiUsageScope(), default)).Allowed.Should().BeTrue();
        guard.WarnedKeys.Should().ContainSingle().Which.Should().Be("ai-spend:daily:20261201");
    }

    [Fact]
    public void Warning_ratio_outside_range_is_rejected()
    {
        var act = () => new AiBudgetGuard(new InMemoryAiSpendStore(), new ManualClock(), TestOptions.Create(o => o.Budget.WarnAtRatio = 1.5m));
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
