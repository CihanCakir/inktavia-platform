"""Extra post-run S7 guard for the controlled 100-VU dev profile. Never starts traffic."""
import argparse
import json
import math
from pathlib import Path
import re

FIRST_P99_MS = 15_000
REQUESTS = 300
INBOX = 4 * REQUESTS


def require(condition):
    if not condition:
        raise ValueError("missing or inconsistent S7 evidence")


def number(x):
    return type(x) in (int, float) and math.isfinite(x) and x >= 0


def check(run, audit, delivery, tag):
    """Only call after the underlying safety audit. No bypass of its checks."""
    require(re.fullmatch(r"sha-[a-f0-9]{7,40}", tag))
    require(run["release"]["tag"] == delivery["tag"] == tag)
    require(isinstance(run["job"], str) and run["job"].strip()
            and run["job"] == audit["job"] == delivery["job"])
    state = audit["state"]
    lane = state["lanes"]["s7"]
    require(state["stage"] == "complete" and lane["ok"] is True)
    require(delivery["volume"] == state["vu"] == 100 and state["pool"] == 10)
    require(state["cpuActual"] == [75000, 100000] and state["cpuRestored"] == [30000, 100000])
    require(state["restored"] is True and state["removed"] is True and state["isolated"] is False)
    require(lane["requests"] == 1225 and lane["checks"] == 925)
    require(lane["cycles"] == state["iterations"] == delivery["rows"] == REQUESTS)
    require(delivery["complete"] is True)
    require(state["outboxEmpty"] is True and audit["dbPending"] == "0")
    db = state["db"]
    require(db["sr"] == REQUESTS and db["status1-1"] == db["status3-3"] == state["matchedBlocked"] == INBOX)
    consumer = audit["consumer"]
    require(consumer["requests"] == REQUESTS)
    for x in (db["status3-1"], consumer["warnings"], consumer["missing"]):
        require(type(x) is int and x == 0)
    # Three slices for S7 alone, four in a paired S6/S7 run.
    logs = audit["elk"]
    require(len(logs) == (4 if "s6" in state["lanes"] else 3))
    for entry in logs:
        require(all(type(entry[k]) is int and entry[k] >= 0 for k in ("total", "errors", "smtp", "transport")))
        require(entry["total"] >= entry["errors"] == entry["smtp"] and entry["transport"] == 0)
    require(sum(x["smtp"] for x in logs) == INBOX)
    count, median, p95, p99 = delivery["FirstCreatedMs"]
    require(count == REQUESTS and all(number(x) for x in (median, p95, p99)) and median <= p95 <= p99)
    return {"firstCreatedP99Ms": p99, "limitMs": FIRST_P99_MS, "withinBudget": p99 <= FIRST_P99_MS}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("--tag", required=True)
    args = parser.parse_args()
    try:
        folder = args.directory
        audit, = folder.glob("audit-100-*.json")
        run = json.loads((folder / "run-100.json").read_text())
        result = check(run, json.loads(audit.read_text()),
                       json.loads((folder / "delivery-stages.json").read_text()), args.tag)
    except (ValueError, OSError, KeyError, TypeError, OverflowError):
        print('{"error":"Incomplete or inconsistent delivery evidence"}')
        return 2
    print(json.dumps(result, allow_nan=False))
    return 0 if result["withinBudget"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
