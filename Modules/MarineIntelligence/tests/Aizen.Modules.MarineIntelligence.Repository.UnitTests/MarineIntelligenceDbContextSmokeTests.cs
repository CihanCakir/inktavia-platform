using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.MarineIntelligence.Repository.UnitTests;

public sealed class MarineIntelligenceDbContextSmokeTests
{
    [Fact]
    public void Model_CanBeBuilt()
    {
        var options = new DbContextOptionsBuilder<MarineIntelligenceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var context = new MarineIntelligenceDbContext(options);

        Assert.NotNull(context.Model);
    }
}
