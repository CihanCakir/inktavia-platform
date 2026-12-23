using System.Runtime.InteropServices;

namespace Aizen.Modules.Notification.Application.Command.SendNotification;

/// <summary>
/// Optional logical-flow thread CPU attribution for a sequential notification handler.
/// Not a process-wide profiler. I/O waits and work that suppresses ExecutionContext are excluded.
/// </summary>
internal sealed class DeliveryCpu : IDisposable
{
    internal enum Part { Lookup, Locale, Render, Insert, Dispatch, Refresh, Publish }
    private static readonly AsyncLocal<DeliveryCpu?> Current = new(OnFlowChanged);
    [ThreadStatic] private static long _start;
    private readonly DeliveryCpu? _parent;
    private readonly long[] _nanoseconds = new long[7];
    private int _part;
    private int _invalid;
    internal bool Valid => Volatile.Read(ref _invalid) == 0;
    internal double Ms(Part part) => Interlocked.Read(ref _nanoseconds[(int)part]) / 1_000_000d;

    private DeliveryCpu()
    {
        _parent = Current.Value;
        Current.Value = this;
    }

    internal static bool Enabled { get; } = EnabledHere(
        Environment.GetEnvironmentVariable("RequestProfile__Enabled"),
        () => File.ReadAllText("/var/run/secrets/kubernetes.io/serviceaccount/namespace"));

    internal static bool EnabledHere(string? flag, Func<string> ns)
    {
        if (flag != "1") return false;
        try { return ns().Trim() == "inktavia-dev"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static DeliveryCpu? Begin(bool enabled) =>
        enabled && OperatingSystem.IsLinux() && Environment.Is64BitProcess && Now() > 0 ? new() : null;

    public void Dispose()
    {
        if (ReferenceEquals(Current.Value, this)) Current.Value = _parent;
    }

    internal void Next(Part part)
    {
        long now = Now();
        Charge(now);
        Volatile.Write(ref _part, (int)part);
        _start = now;
    }

    // Switching out and resuming on another thread starts a fresh interval. Never
    // subtract timestamps from different threads or let a callback throw into the runtime.
    private static void OnFlowChanged(AsyncLocalValueChangedArgs<DeliveryCpu?> change)
    {
        long now = Now();
        change.PreviousValue?.Charge(now);
        _start = now;
    }

    private void Charge(long now)
    {
        if (_start <= 0 || now < _start) Interlocked.Exchange(ref _invalid, 1);
        else Interlocked.Add(ref _nanoseconds[Volatile.Read(ref _part)], now - _start);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Time { public long Seconds; public long Nanoseconds; }

    [DllImport("libc", EntryPoint = "clock_gettime")]
    private static extern int ThreadTime(int clock, out Time time);

    private static long Now()
    {
        try
        {
            const int ThreadCpu = 3; // Linux CLOCK_THREAD_CPUTIME_ID on 64-bit hosts
            return ThreadTime(ThreadCpu, out var t) == 0 ? unchecked(t.Seconds * 1_000_000_000 + t.Nanoseconds) : 0;
        }
        catch (Exception) { return 0; } // optional diagnostics must never stop delivery
    }
}
