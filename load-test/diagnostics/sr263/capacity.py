"""Offline checks for one ServiceRequest load-test release. No credentials, writes or network."""
import json
import math
import sys


def count(x):
    if type(x) is not int or x < 0:
        raise ValueError("expected nonnegative integer")
    return x


def capacity(maximum, reserved, other, environments):
    """Model two scenarios, NOT a measured connection count or permission to scale.

    environments is a list of [replicas, {service: [pool_limit, ...]}].
    other includes non-app connections, surge replicas and desired margin.
    """
    available = count(maximum) - count(reserved) - count(other)
    if available < 0 or not environments:
        raise ValueError("invalid capacity")
    shared = separate = 0
    for copies, services in environments:
        count(copies)
        if not services:
            raise ValueError("missing pools")
        for limits in services.values():
            if not limits or not all(count(v) for v in limits):
                raise ValueError("unknown pool limit")
            shared += copies * max(limits)
            separate += copies * sum(limits)
    return dict(available=available, one_pool_per_service=shared, independent_pools=separate,
                shared_headroom=available-shared, independent_headroom=available-separate)


def memory(at, started, limit, values, restarts, reason=None):
    """One pod/container generation only. Working set peaks are not RSS or OOM predictions."""
    def valid(v):
        return type(v) in (int, float) and math.isfinite(v) and v >= 0

    if not all(map(valid, (at, started, limit))) or started > at or not limit:
        raise ValueError("invalid container")
    count(restarts)
    begin = max(at-43200, started)
    rows = []
    for t, v in values:
        if not valid(t) or not valid(v) or t > at or (rows and t <= rows[-1][0]):
            raise ValueError("invalid or mixed series")
        if t >= begin:
            rows.append((t, v))
    if not rows:
        raise ValueError("no data for this generation")
    stamps = [begin] + [t for t, _ in rows] + [at]
    gap = max(b-a for a, b in zip(stamps, stamps[1:]))
    peak = max(v for _, v in rows)
    return dict(seconds=at-begin, max_gap=gap, complete_12h=(at-started >= 43200 and gap <= 90),
                latest_age=at-rows[-1][0], peak_pct=round(100*peak/limit, 2),
                last_pct=round(100*rows[-1][1]/limit, 2), restarts=restarts, last_reason=reason)


def drained(outbox_before, ready, unacked, outbox_after, expected, persisted, blocked, external):
    """One observation only. Keep the egress fence until repeated quiet observations.
    Include ALL outbox rows (leased, deferred and quarantined). Never treat an error as zero.
    This does not replace consumer health, dead-letter deltas or explicit fence verification.
    """
    pending = sum(map(count, (outbox_before, ready, unacked, outbox_after, external)))
    return pending == 0 and count(expected) == count(persisted) == count(blocked) and expected > 0


if __name__ == "__main__":
    fn = {"capacity": capacity, "memory": memory, "drained": drained}[sys.argv[1]]
    print(json.dumps(fn(**json.load(sys.stdin)), allow_nan=False))
