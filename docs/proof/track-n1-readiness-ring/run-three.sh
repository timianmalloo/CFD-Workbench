#!/usr/bin/env bash
# Track N1 evidence: run the join's readiness-ring step three times on a built Release tree and keep each run's output
# and ring log. Run from the repo root after `bash tools/run-tests.sh` (which builds the Desktop test exe):
#
#   bash docs/proof/track-n1-readiness-ring/run-three.sh <out-dir>
#
# Each run's step output goes to <out-dir>/step-<n>.out and its ring log to <out-dir>/readiness-<n>.log (the step
# writes .tmp-readiness/readiness.log and overwrites it per run). One summary line per run: exit, the step's
# READINESS-WALL line and READINESS-COUNTS line. Exit: the number of runs whose step exited non-zero.
out="${1:?usage: run-three.sh <out-dir>}"
mkdir -p "$out"
red=0
for n in 1 2 3; do
  bash tools/readiness-ring.sh > "$out/step-$n.out" 2>&1
  status=$?
  [ "$status" -eq 0 ] || red=$((red + 1))
  cp .tmp-readiness/readiness.log "$out/readiness-$n.log" 2>/dev/null || echo "run $n: no ring log"
  echo "run $n: exit $status | $(grep '^READINESS-WALL' "$out/step-$n.out") | $(grep '^READINESS-COUNTS' "$out/step-$n.out")"
done
exit "$red"
