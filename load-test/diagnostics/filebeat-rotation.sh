#!/bin/bash
# Run with Filebeat 8.15.3 in a disposable unprivileged container.
# Pass the ConfigMap manifest on stdin. Only input scan options are used.
# This test owns its synthetic directory. Never attach host log volumes or a real output.
set -euo pipefail
d=$(mktemp -d)
trap 'if [[ -n ${pid:-} ]]; then kill "$pid" 2>/dev/null || true; fi; rm -rf "$d"' EXIT
cd "$d"
mkdir logs
# Use actual path globs and scanner settings, without Kubernetes access or a network output.
sed -n '/^    filebeat.inputs:/,/^    processors:/{ /^    processors:/d;s/^    //;p; }' |
awk '/^  - type:/{skip=0} /^    processors:/{skip=1} !skip' | sed "s|/var/log/containers/|$d/logs/|g" > input.yml
cat >> input.yml <<'YML'
queue.mem.flush.timeout: 1s
output.console:
  pretty: false
logging.metrics.enabled: false
YML
beat=${FILEBEAT:-/usr/share/filebeat/filebeat}
"$beat" -e --path.home /usr/share/filebeat --path.data "$d/data" -c "$d/input.yml" > events 2> log &
pid=$!
for i in {1..80}; do
  grep -q 'Inputs completed' log && break
  kill -0 "$pid" || { tail -3 log;exit 2; }
  sleep .1
done
grep -q 'Inputs completed' log || { tail -3 log;exit 3; }
sleep 1
target=logs/aizen-notification-abc-001_inktavia-dev_aizen-notification-abcdef.log
ln -s ../current "$target"
write_batch(){
  for ((i=$1; i<=$2; i++)); do printf '2026-12-23T00:00:05.123456789Z stdout F fixture-%04d\n' "$i"; done
}
write_batch 1 52 >current
sleep 3
mv current rotated
write_batch 53 600 >current
write_batch 601 601 >logs/aizen-test-001_inktavia-dev_aizen-test-xyz.log
sleep 15
grep -oE 'fixture-[0-9]{4}' events > ids || true
echo "first=$(grep -cE 'fixture-00(0[1-9]|[1-4][0-9]|5[0-2])$' ids || true) total=$(wc -l <ids) unique=$(sort -u ids|wc -l)"
write_batch 1 601 | awk '{print $4}' | sort >expected
sort ids >actual
test "$(cat expected)" = "$(cat actual)"
