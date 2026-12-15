using Aizen.Core.UnitOfWork.Abstraction;
using Aizen.Modules.MarineIntelligence.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using MiniUow;

namespace Aizen.Modules.MarineIntelligence.Application.UnitTests.Fakes;

/// <summary>Forwards every call to a real (InMemory) <see cref="MarineIntelligenceDbContext"/> — a mock would
/// need SaveChangesAsync configured to do nothing useful; the executor tests need the saves to actually happen.</summary>
public sealed class RealDbUnitOfWork : IAizenUnitOfWork<MarineIntelligenceDbContext>
{
    private readonly MarineIntelligenceDbContext _db;

    public RealDbUnitOfWork(MarineIntelligenceDbContext db) => _db = db;

    public DbContext DbContext => _db;
    public MarineIntelligenceDbContext Context => _db;

    public IRepository<TEntity> GetRepository<TEntity>() where TEntity : class => throw new NotSupportedException();
    public int SaveChanges() => _db.SaveChanges();
    public Task<int> SaveChangesAsync() => _db.SaveChangesAsync();

    public void Dispose()
    {
        // The test owns and disposes the real db context itself.
    }
}
