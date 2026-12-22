using Aizen.Modules.ServiceRequest.Repository;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class DatabaseStageTests
{
    [Fact]
    public async Task AsyncTransactionsReportDistinctStagesWithinTheirOwnScope()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ServiceRequestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddServiceRequestRepository();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        var db = first.ServiceProvider.GetRequiredService<ServiceRequestDbContext>();
        var stages = first.ServiceProvider.GetRequiredService<DatabaseStages>();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.Equal(1, stages.OpenCount);
            Assert.Equal(1, stages.BeginCount);
            Assert.Equal(0, stages.CommitCount);
            await db.SaveChangesAsync();
            Assert.Equal(1, stages.SaveCount);
            await tx.CommitAsync();
        }
        Assert.Equal(1, stages.CommitCount);
        Assert.True(stages.OpenMs >= 0 && stages.BeginMs >= 0 && stages.CommitMs >= 0);
        await using (var tx = await db.Database.BeginTransactionAsync())
            await tx.RollbackAsync();
        Assert.Equal(2, stages.BeginCount);
        Assert.Equal(1, stages.CommitCount);
        Assert.Equal(0, second.ServiceProvider.GetRequiredService<DatabaseStages>().OpenCount);
    }
}
