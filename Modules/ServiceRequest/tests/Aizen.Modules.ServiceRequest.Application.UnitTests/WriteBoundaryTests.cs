using Aizen.Modules.ServiceRequest.Abstraction.Constants;
using Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aizen.Modules.ServiceRequest.Application.UnitTests;

public sealed class WriteBoundaryTests
{
    private static ServiceRequestDbContext Db() => new(new DbContextOptionsBuilder<ServiceRequestDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveFailureRollsBackAllWritesAndRestoresSetting(bool publish)
    {
        await using var db = Db();
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("CREATE TABLE sample (Id INTEGER PRIMARY KEY)");
        async Task<int> Decorator(CancellationToken ct)
        {
            Assert.False(db.Database.AutoSavepointsEnabled);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("INSERT INTO sample VALUES(1)", ct);
            try { return await db.Database.ExecuteSqlRawAsync("INSERT INTO sample VALUES(1)", ct); }
            catch
            {
                await transaction.RollbackAsync(ct);
                throw;
            }
        }
        var create = new CreateServiceRequestCommand(new() { ServiceCategoryCode = "MOTOR_MAINTENANCE" });
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => publish
            ? new WriteBoundary<PublishServiceRequestCommand,int>(db).Handle(new(1), Decorator, default)
            : new WriteBoundary<CreateServiceRequestCommand,int>(db).Handle(create, Decorator, default));
        Assert.True(db.Database.AutoSavepointsEnabled);
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sample").SingleAsync());
    }

    [Fact]
    public async Task PreservesCargoEscrowNestedAndCallerSettings()
    {
        await using var db = Db();
        var cargo = new CreateServiceRequestCommand(new() { ServiceCategoryCode = ServiceRequestServiceCategoryCodes.CargoDrySupply });
        var write = new WriteBoundary<PublishServiceRequestCommand,bool>(db);
        Task<bool> Current(CancellationToken ct) => Task.FromResult(db.Database.AutoSavepointsEnabled);
        Assert.True(await new WriteBoundary<CreateServiceRequestCommand,bool>(db).Handle(cargo, Current, default));
        await using (var tx = await db.Database.BeginTransactionAsync())
            Assert.True(await write.Handle(new(1), Current, default));
        Assert.False(await write.Handle(new(1), Current, default));
        Assert.True(db.Database.AutoSavepointsEnabled);
        db.Database.AutoSavepointsEnabled = false;
        Assert.False(await write.Handle(new(1), Current, default));
        Assert.False(db.Database.AutoSavepointsEnabled);
    }

    [Fact]
    public async Task PreservesSavepointsForRetryingNpgsqlStrategy()
    {
        await using var db = new ServiceRequestDbContext(new DbContextOptionsBuilder<ServiceRequestDbContext>()
            .UseNpgsql("Host=localhost;Database=unused", pg => pg.EnableRetryOnFailure()).Options);
        var behavior = new WriteBoundary<PublishServiceRequestCommand,bool>(db);
        Assert.True(await behavior.Handle(new(1), _ => Task.FromResult(db.Database.AutoSavepointsEnabled), default));
        Assert.True(db.Database.AutoSavepointsEnabled);
    }
}
