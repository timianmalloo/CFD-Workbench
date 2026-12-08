#!/usr/bin/env bash
# rings.sh <tag> <count>: runs tools/readiness-ring.sh <count> times, each log kept in the scratchpad.
set -u
tag="$1"; count="$2"
root="$(cd "$(dirname "$0")/../../.." && pwd -P)"
out="${R1_OUT:-${TMPDIR:-/tmp}/track-r1}"; mkdir -p "$out"
cd "$root" || exit 2
for i in $(seq 1 "$count"); do
  mkdir -p "$out/$tag-$i"
  READINESS_LOG_DIR="$out/$tag-$i" bash tools/readiness-ring.sh > "$out/$tag-$i.out" 2>&1
  rc=$?
  echo "== ring $tag-$i exit $rc"
  cat "$out/$tag-$i.out"
  grep -E '^(FAIL|PASS) Readiness_(Orbit|CameraStep|WindowRenderPlan3d)|READINESS-LOAD Readiness_(Orbit|WindowRenderPlan3d)|^READINESS Readiness_Orbit|WindowRenderPlan3d median' "$out/$tag-$i/readiness.log" | cut -c1-200
done
