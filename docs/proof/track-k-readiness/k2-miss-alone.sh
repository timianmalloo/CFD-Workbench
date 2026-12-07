#!/usr/bin/env bash
# Track K2: each Ruling 81 budget check that can print READINESS-MISS, alone, 3 times, nothing else running.
# Writes miss-<check>-<n>.log and one line per run to miss.txt (the measured value lines and the verdict).
set -uo pipefail
out=${K2_OUT:?set K2_OUT to a log folder outside .tmp-tests (the gate clears .tmp-tests)}
for check in Readiness_OrbitFrameP95Under33Ms Readiness_SectionReleaseFreeze_Under50Ms Readiness_SectionDragMove_Under16Ms \
             Readiness_CameraStep_NoPaneRefresh_Under8Ms Readiness_WindowRenderPlan3d_Under33Ms AnalysisLayers_WindowRendersAndPeersFollowVisibility; do
  for n in 1 2 3; do
    bash "$(dirname "$0")/k2-run.sh" "miss-$check-$n" --readiness "$check" > /dev/null
    log="$out/miss-$check-$n.log"
    printf '%s run %s: %s\n' "$check" "$n" "$(grep -E "^(PASS|FAIL|READINESS|READINESS-MISS) " "$log" | grep -v "^READINESS SCALE" | tr '\n' ' ' | cut -c1-600)" >> "$out/miss.txt"
  done
done
echo done >> "$out/miss.txt"
