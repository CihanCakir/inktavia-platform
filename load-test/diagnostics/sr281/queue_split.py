"""Read an existing dev RabbitMQ CLI snapshot, without polling or logging other queues."""

QUEUE = "ServiceRequestPublished"


def split_counts(snapshot):
    values = [line.split("\t") for line in snapshot.splitlines()
              if line.split("\t", 1)[0] == QUEUE]
    if len(values) != 1 or len(values[0]) != 4:
        raise ValueError("expected one complete ServiceRequestPublished row")
    _, ready, unacked, consumers = values[0]
    if not all(v.isascii() and v.isdecimal() for v in (ready, unacked, consumers)):
        raise ValueError("invalid queue counters")
    return dict(ready=int(ready), unacked=int(unacked), consumers=int(consumers))


def summarize(samples):
    if not samples:
        raise ValueError("missing queue samples")
    last = -1
    peaks = dict(ready=0, unacked=0, total=0)
    at_peak = None
    for t, row in samples:
        if type(t) is not int or t <= last:
            raise ValueError("non-monotone timestamps")
        last = t
        if any(type(row.get(k)) is not int or row[k] < 0
               for k in ("ready", "unacked", "consumers")):
            raise ValueError("incomplete queue sample")
        if row["consumers"] == 0:
            raise ValueError("no consumer")
        for k in ("ready", "unacked"):
            peaks[k] = max(peaks[k], row[k])
        total = row["ready"] + row["unacked"]
        if at_peak is None or total > peaks["total"]:
            peaks["total"] = total
            at_peak = dict(time=t, ready=row["ready"], unacked=row["unacked"])
    if not at_peak or row["ready"] + row["unacked"] != 0:
        raise ValueError("missing final empty queue sample")
    return dict(count=len(samples), peaks=peaks, at_peak=at_peak)
