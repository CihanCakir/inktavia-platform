using System.Threading.Channels;

namespace Aizen.Modules.MarineIntelligence.Application.Assessment;

/// <summary>Enqueues a run id for the background executor to pick up (decision 2). Commands depend on this
/// interface only; the host's runner service reads from <see cref="AssessmentRunQueue.Reader"/> directly.</summary>
public interface IAssessmentRunQueue
{
    void Enqueue(long runId);
}

/// <summary>
/// The bounded in-process queue (decision 2's fallback — no Channel/BackgroundService convention exists
/// elsewhere in this repo, and MI has no Hangfire/Scheduler wiring). Cross-replica correctness comes from
/// <c>AgentRunEntity</c>'s own lease, not from this queue — this is only a same-process "wake up and look at
/// this run now" fast path; the recovery sweep is what actually guarantees a stuck run gets picked up again,
/// on this replica or another.
/// </summary>
public sealed class AssessmentRunQueue : IAssessmentRunQueue
{
    private readonly Channel<long> _channel = Channel.CreateBounded<long>(new BoundedChannelOptions(capacity: 500)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false,
    });

    public void Enqueue(long runId) => _channel.Writer.TryWrite(runId);

    /// <summary>Consumed only by <c>AssessmentRunnerService</c> (the host's hosted service).</summary>
    public ChannelReader<long> Reader => _channel.Reader;
}
