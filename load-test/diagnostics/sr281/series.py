"""Compare three audited dev trials. No cluster credentials, execution or release approval."""
import argparse
import json
import math
from pathlib import Path
import re
from statistics import median

LANES = {"s6": ("vessel-create", "vessel-set-location", "vessel-archive"),
         "s7": ("sr-create", "sr-detail", "sr-cancel")}


def require(value):
    if not value:
        raise ValueError("missing, invalid or mismatched evidence")


def valid(x):
    return type(x) in (int, float) and math.isfinite(x) and x >= 0


def load(folder):
    def read(name):
        return json.loads((folder / name).read_text(encoding="utf-8"))
    audit, = folder.glob("audit-100-*.json")
    return (read("run-100.json"), read(audit.name), read("safe100.json"),
            read("delivery-stages.json"), read("latency-gate.json"))


def summarize(packets, tag):
    require(len(packets) == 3 and re.fullmatch("sha-[a-f0-9]{7,40}", tag))
    reference = packets[0][0]
    sample = packets[0][1]
    jobs, last, rows = set(), 0, []
    for run, audit, cert, delivery, latency in packets:
        job = run["job"]
        require(isinstance(job, str) and job.strip() and job not in jobs)
        require(all(obj["job"] == job for obj in (audit, cert, delivery, latency)))
        jobs.add(job)
        require(tag == run["release"]["tag"] == delivery["tag"] == latency["tag"])
        require(run["release"] == reference["release"] and run["qa"] == reference["qa"])
        s = audit["state"]
        require(s["hashes"] and s["hashes"] == sample["state"]["hashes"])
        require(s["fixture"] is True and audit["cohort"] and audit["cohort"] == sample["cohort"])
        require(cert["safe"] is True and s["stage"] == "complete")
        require(s["vu"] == 100 and s["pool"] == 10 and s["cpuActual"] == [75000, 100000])
        require(s["cpuRestored"] == [30000, 100000] and s["restored"] is True
                and s["removed"] is True and s["isolated"] is False)
        require(audit["grafana"] == "ok" and audit["fleet"] == [17, 17])
        times = audit["windows"]
        require(len(times) == 5 and all(valid(t) for t in times) and last < times[0]
                and all(a < b for a, b in zip(times, times[1:])))
        last = times[-1]
        row = {}
        for lane, steps in LANES.items():
            stats = s["lanes"][lane]
            require(stats["ok"] is True and stats["cycles"] == 300 and stats["checks"] == 925
                    and stats["requests"] == 1225 and set(stats["stats"]) == set(steps))
            for step in steps:
                p95, p99 = stats["stats"][step]
                require(valid(p95) and valid(p99) and 0 < p95 <= p99)
                row[step] = p99
        require(delivery["complete"] is True and delivery["rows"] == 300)
        n, p50, p95, p99 = delivery["FirstCreatedMs"]
        require(n == 300 and all(valid(x) for x in (p50, p95, p99)) and p50 <= p95 <= p99)
        require(latency["limitMs"] == 15000 and latency["firstCreatedP99Ms"] == p99
                and latency["withinBudget"] is (p99 <= 15000))
        require(valid(audit["peak"]) and valid(audit["drain"]))
        under = max(row.values()) < 3000 and audit["peak"] < 125 and audit["drain"] < 100
        require(cert["pass"] is under)
        row.update(first_inbox_ms=p99, queue_peak=audit["peak"], drain_s=audit["drain"])
        rows.append(row)
    return {"tag": tag, "trials": rows, "median": {k: median(x[k] for x in rows) for k in rows[0]},
            "within_targets": [p[2]["pass"] and p[4]["withinBudget"] for p in packets]}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--tag", required=True)
    args = parser.parse_args()
    try:
        result = summarize([load(args.root / f"trial{i}") for i in (1, 2, 3)], args.tag)
    except (OSError, ValueError, KeyError, TypeError, OverflowError):
        parser.exit(2, "Incomplete or inconsistent series\n")
    print(json.dumps(result, allow_nan=False))
    raise SystemExit(0 if all(result["within_targets"]) else 1)
