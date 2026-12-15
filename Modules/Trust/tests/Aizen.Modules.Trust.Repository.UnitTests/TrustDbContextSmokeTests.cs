using Aizen.Modules.Trust.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.Trust.Repository.UnitTests;

public sealed class TrustDbContextSmokeTests
{
    [Fact]
    public void Model_CanBeBuilt()
    {
        var options = new DbContextOptionsBuilder<TrustDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var context = new TrustDbContext(options);

        Assert.NotNull(context.Model);
    }
}
