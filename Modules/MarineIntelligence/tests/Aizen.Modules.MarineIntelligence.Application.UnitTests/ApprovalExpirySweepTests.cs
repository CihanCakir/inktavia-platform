using Aizen.Modules.MarineIntelligence.Abstraction.Enum;
using Aizen.Modules.MarineIntelligence.Application.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Approval;
using Aizen.Modules.MarineIntelligence.Domain.Entities.Runs;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests;

/// <summary>marine-intelligence/05 decisions 1, 3, 11: approval-window and grant expiry are pure status
/// transitions, independent of any lease or executor.</summary>
public sealed class ApprovalExpirySweepTests
{
    private const long OwnerUserId = 42;
    private const long VesselId = 1;
    private const string ExecutorId = "exec-1";

    private static MarineIntelligenceDbContext NewDb() => new(new DbContextOptionsBuilder<MarineIntelligenceDbContext>()
        .UseInMemoryDatabase($"mi-expiry-sweep-{Guid.NewGuid():N}").Options);

    [Fact]
    public async Task ExpireApprovalWindowsAsync_ExpiresOnlyThosePastTheirWindow()
    {
        var db = NewDb();
        var utcNow = DateTime.UtcNow;

        var pastWindow = AgentRunEntity.Create(OwnerUserId, VesselId);
        pastWindow.Start(ExecutorId, utcNow.AddHours(-80), TimeSpan.FromMinutes(2));
        pastWindow.RequestApproval(ExecutorId, utcNow.AddHours(-80), utcNow.AddHours(-80) + TimeSpan.FromHours(72));
        db.AgentRuns.Add(pastWindow);

        var withinWindow = AgentRunEntity.Create(OwnerUserId, VesselId);
        withinWindow.Start(ExecutorId, utcNow, TimeSpan.FromMinutes(2));
        withinWindow.RequestApproval(ExecutorId, utcNow, utcNow + TimeSpan.FromHours(72));
        db.AgentRuns.Add(withinWindow);
        await db.SaveChangesAsync();

        var sweep = new ApprovalExpirySweep(db);
        var count = await sweep.ExpireApprovalWindowsAsync(utcNow, CancellationToken.None);

        count.Should().Be(1);
        (await db.AgentRuns.FindAsync(pastWindow.Id))!.Status.Should().Be(AgentRunStatus.Expired);
        (await db.AgentRuns.FindAsync(withinWindow.Id))!.Status.Should().Be(AgentRunStatus.AwaitingApproval);
    }

    [Fact]
    public async Task ExpireGrantsAsync_ExpiresOnlyActiveGrantsPastTheirOwnTtl()
    {
        var db = NewDb();
        var utcNow = DateTime.UtcNow;

        var expiredGrant = ApprovalGrantEntity.Create(
            1, OwnerUserId, "create_service_request", "1", AgentActionLevel.ExecuteLow, "hash-1", 1,
            utcNow.AddMinutes(-20), TimeSpan.FromMinutes(10));
        var freshGrant = ApprovalGrantEntity.Create(
            2, OwnerUserId, "create_service_request", "1", AgentActionLevel.ExecuteLow, "hash-2", 1,
            utcNow, TimeSpan.FromMinutes(10));
        db.ApprovalGrants.AddRange(expiredGrant, freshGrant);
        await db.SaveChangesAsync();

        var sweep = new ApprovalExpirySweep(db);
        var count = await sweep.ExpireGrantsAsync(utcNow, CancellationToken.None);

        count.Should().Be(1);
        (await db.ApprovalGrants.FindAsync(expiredGrant.Id))!.Status.Should().Be(ApprovalGrantStatus.Expired);
        (await db.ApprovalGrants.FindAsync(freshGrant.Id))!.Status.Should().Be(ApprovalGrantStatus.Active);
    }

    [Fact]
    public async Task ExpireGrantsAsync_NeverTouchesAConsumedGrant_EvenIfItsOriginalTtlHasLongPassed()
    {
        var db = NewDb();
        var utcNow = DateTime.UtcNow;
        var grant = ApprovalGrantEntity.Create(
            1, OwnerUserId, "create_service_request", "1", AgentActionLevel.ExecuteLow, "hash-1", 1,
            utcNow.AddMinutes(-20), TimeSpan.FromMinutes(10));
        grant.Consume(utcNow.AddMinutes(-15));
        db.ApprovalGrants.Add(grant);
        await db.SaveChangesAsync();

        var sweep = new ApprovalExpirySweep(db);
        var count = await sweep.ExpireGrantsAsync(utcNow, CancellationToken.None);

        count.Should().Be(0);
        (await db.ApprovalGrants.FindAsync(grant.Id))!.Status.Should().Be(ApprovalGrantStatus.Consumed);
    }
}
