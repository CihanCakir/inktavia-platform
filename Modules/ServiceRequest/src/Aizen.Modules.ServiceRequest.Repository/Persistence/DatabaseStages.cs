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

    // Attribute an async open to the first transaction on that lease only.
    // Includes physical open, pool acquisition and any scheduling delay.
    private DbConnection? _candidate;
    private double _candidateMs;
    public int TransactionLeaseCount { get; private set; }
    public double TransactionLeaseOpenMs { get; private set; }
    public int SavepointCount { get; private set; }

    public int CloseCount { get; private set; }
    public int CommandCount { get; private set; }
    public double HeldMs { get; private set; }
    public double CommandMs { get; private set; }

    internal IInterceptor[] Interceptors() => [new Connections(this), new Commands(this), new Transactions(this), new Writes(this)];

    private sealed class Connections(DatabaseStages stages) : DbConnectionInterceptor
    {
        private long? _opened;

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            // Includes pool acquisition and any physical open. It is not a pool-only timer.
            _opened = Stopwatch.GetTimestamp();
            stages.OpenCount++;
            stages.OpenMs += eventData.Duration.TotalMilliseconds;
            stages._candidate = connection;
            stages._candidateMs = eventData.Duration.TotalMilliseconds;
            return Task.CompletedTask;
        }

        public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
        {
            if (ReferenceEquals(stages._candidate, connection))
                stages._candidate = null;
            _opened = null;
        }

        public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
        {
            if (ReferenceEquals(stages._candidate, connection))
                stages._candidate = null;
            if (_opened is long opened)
            {
                stages.HeldMs += Stopwatch.GetElapsedTime(opened).TotalMilliseconds;
                stages.CloseCount++;
                _opened = null;
            }
            return Task.CompletedTask;
        }
    }

    // Client-side execute duration. Reader materialization and result iteration are excluded.
    private sealed class Commands(DatabaseStages stages) : DbCommandInterceptor
    {
        private ValueTask<T> Record<T>(CommandExecutedEventData data, T result)
        {
            stages.CommandCount++;
            stages.CommandMs += data.Duration.TotalMilliseconds;
            return ValueTask.FromResult(result);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
            => Record(eventData, result);

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
            => Record(eventData, result);

        public override ValueTask<object?> ScalarExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
            => Record(eventData, result);
    }

    private sealed class Transactions(DatabaseStages stages) : DbTransactionInterceptor
    {
        public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
            TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
        {
            if (ReferenceEquals(stages._candidate, connection))
            {
                stages.TransactionLeaseCount++;
                stages.TransactionLeaseOpenMs += stages._candidateMs;
                stages._candidate = null;
            }
            stages.BeginCount++;
            stages.BeginMs += eventData.Duration.TotalMilliseconds;
            return ValueTask.FromResult(result);
        }

        public override Task CreatedSavepointAsync(DbTransaction transaction, TransactionEventData eventData,
            CancellationToken cancellationToken = default)
        {
            stages.SavepointCount++;
            return Task.CompletedTask;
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
