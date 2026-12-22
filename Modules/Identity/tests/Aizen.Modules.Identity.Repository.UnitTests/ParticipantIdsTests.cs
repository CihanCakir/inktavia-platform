using Aizen.Modules.Identity.Abstraction;
using Aizen.Modules.Identity.Domain.Entities;
using Aizen.Modules.Identity.Repository.Context;
using Aizen.Modules.Identity.Repository.Identity.Repository;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Identity.Repository.UnitTests;

public sealed class ParticipantIdsTests
{
    [Fact]
    public async Task Lookup_projects_only_active_participant_ids_for_the_exact_subject()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new IdentityDbContext(options);
        foreach (var id in new[] { 1, 2, 3 })
        {
            var user = UserEntity.CreateFromKeycloak($"user{id}@example.test", null, $"sub-{id}");
            user.Id = id;
            var profile = UserProfileEntity.Create(user.Id, "Test", "User", default);
            profile.Id = id + 10;
            profile.User = user;
            profile.RoleContext = id == 2 ? WorkshopRoleContext.Organizer : WorkshopRoleContext.Participant;
            profile.IsDeleted = id == 3;
            db.UserProfiles.Add(profile);
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var sut = new UserProfileRepository(db);
        var result = await sut.FindParticipantIdsAsync("sub-1");
        Assert.NotNull(result);
        Assert.Equal(1, result.UserId);
        Assert.Equal(11, result.ProfileId);
        Assert.Null(await sut.FindParticipantIdsAsync("sub-2"));
        Assert.Null(await sut.FindParticipantIdsAsync("sub-3"));
        Assert.Null(await sut.FindParticipantIdsAsync("unknown"));
        Assert.Null(await sut.FindParticipantIdsAsync(" "));
        Assert.Empty(db.ChangeTracker.Entries());
    }
}
