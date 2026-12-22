using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Aizen.Modules.ServiceRequest.Repository.Persistence;

/// <summary>Scoped to the same request as the ServiceRequest DbContext. No SQL or connection details.</summary>
public sealed class DatabaseStages
{
    public int OpenCount { get; private set; }
    public int BeginCount { get; private set; }
    public int CommitCount { get; private set; }
    public int SaveCount { get; private set; }
    public double OpenMs { get; private set; }
    public double BeginMs { get; private set; }
    public double CommitMs { get; private set; }
    public double SaveMs { get; private set; }

    internal IInterceptor[] Interceptors() => [new Connections(this), new Transactions(this), new Writes(this)];

    private sealed class Connections(DatabaseStages stages) : DbConnectionInterceptor
    {
        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            // Includes pool acquisition and any physical open. It is not a pool-only timer.
            stages.OpenCount++;
            stages.OpenMs += eventData.Duration.TotalMilliseconds;
            return Task.CompletedTask;
        }
    }

    private sealed class Transactions(DatabaseStages stages) : DbTransactionInterceptor
    {
        public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
            TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
        {
            stages.BeginCount++;
            stages.BeginMs += eventData.Duration.TotalMilliseconds;
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            stages.CommitCount++;
            stages.CommitMs += eventData.Duration.TotalMilliseconds;
            return Task.CompletedTask;
        }
    }

    private sealed class Writes(DatabaseStages stages) : SaveChangesInterceptor
    {
        private long _start;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            _start = Stopwatch.GetTimestamp();
            return ValueTask.FromResult(result);
        }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            stages.SaveCount++;
            stages.SaveMs += Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
            return ValueTask.FromResult(result);
        }
    }
}
