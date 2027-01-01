#!/usr/bin/env bash
# FS r2: all searches of the fast method, one after another, each in steps of about a minute with one slot.
# usage, from the repository root: bash docs/proof/section-family-r2/searches.sh <heavy.sh> [session id for the slot]
set -u
heavy="${1:?path of heavy.sh}"
who="${2:-fs-r2}"
for step in "rejudge" "plants" "run 0 drag" "run 1 drag" "run 0 lift" "run 1 lift" "run 2 lift" "run 0 thick" "run 1 thick" "run 2 thick" "run 0 calm"; do
  while :; do
    HEAVY_WAIT_S=7200 bash "$heavy" "$who" py -3.15 docs/proof/section-family-r2/search.py $step
    code=$?
    [ "$code" -eq 3 ] && continue
    [ "$code" -eq 0 ] || { echo "stopped at '$step', exit $code"; exit "$code"; }
    break
  done
done
