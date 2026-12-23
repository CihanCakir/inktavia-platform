"""Explain the slow tail of a 100 VU S7 trial using matched events, not sums of p99s."""
import math
import statistics


def slowest_percent(db, timing):
    """Input maps keyed by request id. Return aggregates only; never expose a recipient."""
    if len(db) != 300:
        raise ValueError("expected 300 requests")
    rows = []
    for key, times in db.items():
        observation = timing.get(key, {})
        fields = [times[0], observation.get("PublishedToSendMs"), observation.get("CommitTransitMs"),
                  observation.get("ReceiveToCommitMs"), observation.get("PublishedToCommitMs")]
        if not all(type(v) in (int, float) and math.isfinite(v) and v >= 0 for v in fields):
            raise ValueError("missing or invalid interval")
        first, to_send, transit, pipeline, to_commit = fields
        # Prepare and directed commit may have DIFFERENT send timestamps.
        # Use commit duration minus its measured transport + receive time.
        elapsed_before_send = to_commit - transit - pipeline
        if elapsed_before_send < -0.01 or first < to_commit:
            raise ValueError("inconsistent clocks or unmatched events")
        rows.append(dict(first=first, before_commit_send=max(0, elapsed_before_send),
                         commit_transit=transit, commit_pipeline=pipeline,
                         remaining=first - to_commit, prepare_send=to_send))
    ranked = sorted(rows, key=lambda r: r["first"], reverse=True)
    # Include ties rather than arbitrarily selecting one request.
    slow = [r for r in ranked if r["first"] >= ranked[2]["first"]]
    def means(items):
        return {k: round(statistics.mean(r[k] for r in items), 3) for k in items[0]}
    return dict(count=len(slow), cutoff_ms=round(slow[-1]["first"], 3),
                over_15s=sum(r["first"] > 15000 for r in ranked),
                tail_mean_ms=means(slow), all_mean_ms=means(ranked))
