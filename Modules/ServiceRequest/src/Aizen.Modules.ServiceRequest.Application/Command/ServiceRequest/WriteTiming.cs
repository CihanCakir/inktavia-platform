using System.Diagnostics;
using Aizen.Modules.ServiceRequest.Repository.Persistence;
using Microsoft.Extensions.Logging;

namespace Aizen.Modules.ServiceRequest.Application.Command.ServiceRequest;

/// <summary>Per-command checkpoints only. Pipeline time includes dispatch and the unit of work.</summary>
public sealed class WriteTiming
{
    private readonly long _start = Stopwatch.GetTimestamp();
    private long _handler, _validated, _saving, _saved, _done;
    internal void EnterHandler() => _handler = Stopwatch.GetTimestamp();
    internal void EndValidation() => _validated = Stopwatch.GetTimestamp();
    internal void StartSave() => _saving = Stopwatch.GetTimestamp();
    internal void EndSave() => _saved = Stopwatch.GetTimestamp();
    internal void EndHandler() => _done = Stopwatch.GetTimestamp();

    public void Report(ILogger logger, string operation, DatabaseStages db)
    {
        long end = Stopwatch.GetTimestamp();
        if (_done == 0 || Stopwatch.GetElapsedTime(_start, end).TotalMilliseconds < 500) return;
        // SaveMs is the explicit key-generating save. Publish saves in the outer unit of work.
        logger.LogWarning(
            "Slow SR {Operation} trace={RequestTrace} totalMs={TotalMs} beforeHandlerMs={BeforeMs} loadAndValidateMs={ValidateMs} handlerWorkMs={WorkMs} explicitSaveMs={SaveMs} afterHandlerMs={AfterMs} " +
            "dbOpenMs={DbOpenMs} dbBeginMs={DbBeginMs} dbSaveMs={DbSaveMs} dbCommitMs={DbCommitMs} " +
            "opens={OpenCount} begins={BeginCount} saves={SaveCount} commits={CommitCount} " +
            "dbHeldMs={DbHeldMs} closes={CloseCount} dbCommandMs={DbCommandMs} commands={CommandCount} " +
            "dbTxnLeaseOpenMs={DbTxnLeaseOpenMs} dbTxnLeases={DbTxnLeases} savepoints={Savepoints} " +
            "dbMeasuredTx={DbMeasuredTx} dbBeforeSaveMs={DbBeforeSaveMs} dbBetweenSavesMs={DbBetweenSavesMs} " +
            "dbAfterSaveMs={DbAfterSaveMs} dbReleaseMs={DbReleaseMs} dbEmptySaves={DbEmptySaves} dbSavedEntries={DbSavedEntries}",
            operation, Activity.Current?.TraceId.ToString(), Ms(_start, end), Ms(_start, _handler),
            Ms(_handler, _validated), Ms(_validated, _done), Ms(_saving, _saved), Ms(_done, end),
            Math.Round(db.OpenMs, 2), Math.Round(db.BeginMs, 2), Math.Round(db.SaveMs, 2), Math.Round(db.CommitMs, 2),
            db.OpenCount, db.BeginCount, db.SaveCount, db.CommitCount,
            Math.Round(db.HeldMs, 2), db.CloseCount, Math.Round(db.CommandMs, 2), db.CommandCount,
            Math.Round(db.TransactionLeaseOpenMs, 2), db.TransactionLeaseCount, db.SavepointCount,
            db.MeasuredTransactions, Math.Round(db.BeforeSaveMs, 2), Math.Round(db.BetweenSavesMs, 2),
            Math.Round(db.AfterSaveMs, 2), Math.Round(db.ReleaseMs, 2), db.EmptySaves, db.SavedEntries);
    }

    private static double Ms(long from, long to) => Math.Round(Stopwatch.GetElapsedTime(from, to).TotalMilliseconds, 2);
}
