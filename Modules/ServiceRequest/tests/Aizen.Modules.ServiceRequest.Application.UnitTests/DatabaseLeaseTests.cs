using Aizen.Modules.ServiceRequest.Repository;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class DatabaseLeaseTests
{
    [Fact]
    public async Task SeparatesCheckedOutTimeFromOpeningAndMeasuresEachDatabaseCommandOnce()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ServiceRequestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddServiceRequestRepository();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceRequestDbContext>();
        var stages = scope.ServiceProvider.GetRequiredService<DatabaseStages>();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE sample (n INTEGER)");
            await db.Database.ExecuteSqlRawAsync("INSERT INTO sample VALUES (42)");
            Assert.Equal(42, await db.Database.SqlQueryRaw<int>("SELECT n AS Value FROM sample").SingleAsync());
            Assert.Equal(0, stages.CloseCount);
            await tx.CommitAsync();
        }

        Assert.Equal(1, stages.OpenCount);
        Assert.Equal(1, stages.CloseCount);
        Assert.Equal(3, stages.CommandCount);
        Assert.True(stages.CommandMs > 0);
        Assert.True(stages.HeldMs >= stages.CommandMs);
        var held = stages.HeldMs;

        await using (var second = await db.Database.BeginTransactionAsync())
            await second.RollbackAsync();

        Assert.Equal(2, stages.CloseCount);
        Assert.True(stages.HeldMs > held);
        await using var other = provider.CreateAsyncScope();
        var fresh = other.ServiceProvider.GetRequiredService<DatabaseStages>();
        Assert.Equal(0, fresh.HeldMs);
        Assert.Equal(0, fresh.CommandCount);
    }

    [Fact]
    public async Task PreflightOpenIsExcludedAndSharedLeaseIsCountedOnce()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ServiceRequestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddServiceRequestRepository();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceRequestDbContext>();
        var stages = scope.ServiceProvider.GetRequiredService<DatabaseStages>();
        await db.Database.ExecuteSqlRawAsync("SELECT 1");
        var preflight = stages.OpenMs;
        Assert.Equal(0, stages.TransactionLeaseCount);

        await db.Database.OpenConnectionAsync();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await tx.CreateSavepointAsync("first");
            await tx.CommitAsync();
        }
        await using (var tx = await db.Database.BeginTransactionAsync())
            await tx.RollbackAsync();
        await db.Database.CloseConnectionAsync();

        Assert.Equal(2, stages.OpenCount);
        Assert.Equal(2, stages.BeginCount);
        Assert.Equal(1, stages.TransactionLeaseCount);
        Assert.Equal(stages.OpenMs - preflight, stages.TransactionLeaseOpenMs, 6);
        Assert.Equal(1, stages.SavepointCount);
    }

    [Fact]
    public async Task AttributesGapsToCommittedSavesOnlyAndHandlesSynchronousLeaseReturn()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ServiceRequestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        services.AddServiceRequestRepository();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceRequestDbContext>();
        var stages = scope.ServiceProvider.GetRequiredService<DatabaseStages>();
        await db.Database.OpenConnectionAsync();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }
        Assert.Equal(0, stages.MeasuredTransactions);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.SaveChangesAsync();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        db.Database.CloseConnection();
        Assert.Equal(1, stages.MeasuredTransactions);
        Assert.Equal(3, stages.EmptySaves);
        Assert.Equal(0, stages.SavedEntries);
        Assert.Equal(1, stages.CloseCount);
        Assert.True(stages.BeforeSaveMs > 0 && stages.BetweenSavesMs > 0 && stages.AfterSaveMs > 0);
        Assert.True(stages.ReleaseMs > 0);
        Assert.True(stages.HeldMs >= stages.BeforeSaveMs + stages.BetweenSavesMs + stages.AfterSaveMs + stages.ReleaseMs);
    }
}
