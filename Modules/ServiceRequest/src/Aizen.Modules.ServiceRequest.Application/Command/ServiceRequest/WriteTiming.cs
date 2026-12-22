using System.Diagnostics;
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

    public void Report(ILogger logger, string operation)
    {
        long end = Stopwatch.GetTimestamp();
        if (_done == 0 || Stopwatch.GetElapsedTime(_start, end).TotalMilliseconds < 500) return;
        // SaveMs is the explicit key-generating save. Publish saves in the outer unit of work.
        logger.LogWarning(
            "Slow SR {Operation} trace={RequestTrace} totalMs={TotalMs} beforeHandlerMs={BeforeMs} loadAndValidateMs={ValidateMs} handlerWorkMs={WorkMs} explicitSaveMs={SaveMs} afterHandlerMs={AfterMs}",
            operation, Activity.Current?.TraceId.ToString(), Ms(_start, end), Ms(_start, _handler),
            Ms(_handler, _validated), Ms(_validated, _done), Ms(_saving, _saved), Ms(_done, end));
    }

    private static double Ms(long from, long to) => Math.Round(Stopwatch.GetElapsedTime(from, to).TotalMilliseconds, 2);
}
