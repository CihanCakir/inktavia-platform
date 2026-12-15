using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using FluentAssertions;

namespace Aizen.Modules.MarineIntelligence.Domain.UnitTests;

/// <summary>marine-intelligence/05 decision 3: one-time, short-lived authorization for the approved action.</summary>
public sealed class ApprovalGrantEntityTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private static ApprovalGrantEntity NewGrant() => ApprovalGrantEntity.Create(
        runId: 1, ownerUserId: 42, toolName: "create_service_request", toolVersion: "1",
        actionLevel: AgentActionLevel.ExecuteLow, argumentsHash: "hash-1", proposalVersion: 1, utcNow: T0, ttl: Ttl);

    [Fact]
    public void Create_starts_Active_with_a_fresh_idempotency_key_and_the_given_expiry()
    {
        var grant = NewGrant();

        grant.Status.Should().Be(ApprovalGrantStatus.Active);
        grant.Outcome.Should().BeNull();
        grant.IdempotencyKey.Should().NotBe(Guid.Empty);
        grant.ExpiresAtUtc.Should().Be(T0 + Ttl);
        grant.LocksProposal.Should().BeTrue();
    }

    [Fact]
    public void Consume_is_single_use()
    {
        var grant = NewGrant();

        grant.Consume(T0.AddMinutes(1));
        grant.Status.Should().Be(ApprovalGrantStatus.Consumed);
        grant.ConsumedAtUtc.Should().Be(T0.AddMinutes(1));

        var act = () => grant.Consume(T0.AddMinutes(2));
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Consume_refuses_an_already_expired_grant()
    {
        var grant = NewGrant();

        var act = () => grant.Consume(T0 + Ttl); // expires exactly at T0+Ttl
        act.Should().Throw<InvalidOperationException>();
        grant.Status.Should().Be(ApprovalGrantStatus.Active);
    }

    [Fact]
    public void Expire_only_works_from_Active()
    {
        var grant = NewGrant();
        grant.Consume(T0.AddMinutes(1));

        var act = () => grant.Expire();
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void IsExpired_is_true_only_once_past_the_TTL_and_still_Active()
    {
        var grant = NewGrant();

        grant.IsExpired(T0 + Ttl - TimeSpan.FromSeconds(1)).Should().BeFalse();
        grant.IsExpired(T0 + Ttl).Should().BeTrue();

        grant.Consume(T0.AddMinutes(1));
        grant.IsExpired(T0 + Ttl).Should().BeFalse("a Consumed grant is not 'expired' — Active is the only expirable state");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SetOutcome_requires_Consumed_and_can_only_be_set_once(bool succeeded)
    {
        var grant = NewGrant();

        var beforeConsume = () => grant.SetOutcome(succeeded);
        beforeConsume.Should().Throw<InvalidOperationException>();

        grant.Consume(T0.AddMinutes(1));
        grant.SetOutcome(succeeded);
        grant.Outcome.Should().Be(succeeded ? ApprovalGrantOutcome.Succeeded : ApprovalGrantOutcome.Failed);

        var twice = () => grant.SetOutcome(succeeded);
        twice.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_failed_grant_does_not_lock_the_proposal_but_an_unresolved_or_succeeded_one_does()
    {
        var active = NewGrant();
        active.LocksProposal.Should().BeTrue();

        var unresolved = NewGrant();
        unresolved.Consume(T0.AddMinutes(1));
        unresolved.LocksProposal.Should().BeTrue("still Consumed with no outcome yet — the action might still succeed");

        var succeeded = NewGrant();
        succeeded.Consume(T0.AddMinutes(1));
        succeeded.SetOutcome(true);
        succeeded.LocksProposal.Should().BeTrue();

        var failed = NewGrant();
        failed.Consume(T0.AddMinutes(1));
        failed.SetOutcome(false);
        failed.LocksProposal.Should().BeFalse("a failed attempt must not block the owner from editing and approving again");
    }

    [Fact]
    public void Revoke_only_works_from_Active_and_unlocks_the_proposal()
    {
        var grant = NewGrant();

        grant.Revoke();
        grant.Status.Should().Be(ApprovalGrantStatus.Revoked);
        grant.LocksProposal.Should().BeFalse();

        var act = () => grant.Revoke();
        act.Should().Throw<InvalidOperationException>();
    }
}
