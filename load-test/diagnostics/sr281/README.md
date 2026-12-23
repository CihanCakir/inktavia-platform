# S6/S7 dev measurements

Use the approved dev runner. Keep the same scenario hashes, cohort, QA image and service instances across three 100 VU pairs, with ten ServiceRequest connections and 750m Notification during S7. Keep the five-user smoke test separate. Reject overlapping windows and stop on unsafe evidence. Never suppress a failed performance run.

Run `python3 series.py /path/to/p10 --tag sha-abcdef0` on the protected trial directory after the safety audit and delivery gate have written their results. The command prints k6 per-step p99 in ms, first inbox p99 in ms, queue peak in messages and drain in seconds. Exit 0 means all performance checks passed, 1 means a performance target was missed and 2 means evidence is missing or inconsistent. It assumes trusted runner files. It never grants deployment approval.

To attribute an effect to one code change, hold the profile constant and deploy one behavioral change at a time. When multiple changes ship together report the combined result only. The first trial stays in the comparison even when it differs from later trials.
