"""Join half-second Npgsql samples to cAdvisor counter intervals for ONE pod and S7 run.
Read from stdin. Each counter sample is [epoch_seconds, periods, throttled_periods].
Counts periods, never attributes wall time to a cause. No application or cluster writes.
"""
import json
import math
import statistics
import sys


def number(v):
    if type(v) not in (float, int) or not math.isfinite(v) or v < 0:
        raise ValueError("invalid sample")
    return v


def summarize(samples, counters, start, stop, size):
    if number(stop) <= number(start) or type(size) != int or size <= 0:
        raise ValueError("invalid interval or pool")
    pool = []
    for row in samples:
        t = number(row["t"])
        if start <= t <= stop:
            if number(row["pool"]) != size or number(row["busy"]) > size:
                raise ValueError("different pool or replicas")
            if pool and pool[-1][0] >= t:
                raise ValueError("unsorted samples")
            pool.append((t, number(row["busy"]), number(row["waiting"]) if "waiting" in row else None))
    if len(pool) < 2:
        raise ValueError("no pool data")
    intervals = []
    previous = None
    for raw in counters:
        t, periods, throttled = map(number, raw)
        if previous is not None:
            a, p, c = previous
            if t <= a or p > periods or c > throttled or throttled - c > periods - p:
                raise ValueError("counter reset or mixed pod")
            # Use only complete scrape intervals inside the workload.
            if a >= start and t <= stop and periods > p and t - a <= 45:
                points = [(b, w) for stamp, b, w in pool if a < stamp <= t]
                if points:
                    intervals.append(dict(start=a, end=t, periods=periods-p, limited=throttled-c,
                                          max_wait=max((w for b, w in points if w is not None), default=None),
                                          saturated=sum(b == size for b, w in points), n=len(points)))
        previous = t, periods, throttled
    covered = sum(min(b[0]-a[0], .75) for a,b in zip(pool, pool[1:]))
    cpu = sum(x["end"]-x["start"] for x in intervals)
    if covered < .85*(stop-start) or not intervals or cpu < .5*(stop-start):
        raise ValueError("incomplete sample coverage")
    observed = [w for _,b,w in pool if w is not None]
    complete = len(observed) == len(pool)
    return dict(pool=size, wait_samples=len(observed), waiting_max=max(observed, default=None),
                waiting_p50=statistics.median(observed) if complete else None,
                active_samples=sum(b > 0 for _,b,w in pool),
                saturated_samples=sum(b == size for _,b,w in pool), samples=len(pool),
                waiting_connection_seconds=round(sum(min(b[0]-a[0], .75)*a[2] for a,b in zip(pool,pool[1:])),2) if complete else None,
                observed_cpu_seconds=round(cpu,3), limited_period_pct=round(100*sum(x["limited"] for x in intervals)
                                                    /sum(x["periods"] for x in intervals),2), intervals=intervals)


if __name__ == "__main__":
    print(json.dumps(summarize(**json.load(sys.stdin)), allow_nan=False))
