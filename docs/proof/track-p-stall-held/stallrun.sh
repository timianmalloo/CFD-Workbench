#!/usr/bin/env bash
# Track P: gate-shaped (G) runs of the probed tree, one at a time, until 5 PROBE stall lines are captured or 20 runs are done.
# usage: stallrun.sh <logdir> <label> <probe tree>
set -uo pipefail
logs=$1; label=$2; tree=$3
here=$(cd "$(dirname "$0")" && pwd)
total=0
for ((r = 1; r <= 20 && total < 5; r++)); do
  bash "$here/heldab.sh" "$logs" "$label-$r" G 1 "probe=$tree" | grep -v HELDAB-DONE
  total=$(cat "$logs"/"$label"-*-probe-1.log | grep -c '^PROBE stall')
  echo "after run $r: stalls $total"
done
cat "$logs"/"$label"-*.tsv > "$logs/$label.tsv"
echo "STALLRUN-DONE $label runs $((r - 1)) stalls $total"
