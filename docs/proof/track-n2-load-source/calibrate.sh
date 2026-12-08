#!/usr/bin/env bash
# Track N2 calibration of the Windows load source (other-busy-cpus): 10 samples idle, 10 under run-tests.sh's
# Desktop+Core load, 10 straight after run-tests.sh. One sample = one readiness subset run (the Ruling 81 frame checks
# plus SectionReleaseFreeze) and one planted spinning frame; each prints READINESS-LOAD / MEASURE lines with the load.
# Usage: calibrate.sh <out-dir> [phases...]   (phases: idle loaded after; default all three)
set -uo pipefail
root=/d/Projects/CFD-Workbench-tests-windows-load-source
out="$1"; shift; mkdir -p "$out"
phases="${*:-idle loaded after}"
exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
subset="Readiness_OrbitFrameP95Under33Ms,Readiness_WindowRenderPlan3d_Under33Ms,Readiness_SectionReleaseFreeze_Under50Ms,Readiness_CameraStep_NoPaneRefresh_Under8Ms"
cd "$root" || exit 1

procs() {   # test harness processes alive now (other than the sample's own)
  local list; list=$(tasklist 2>/dev/null)
  printf 'desktop=%s core=%s analysis=%s cli=%s' \
    "$(grep -c 'CfdWorkbench.Desktop.Tests' <<<"$list")" "$(grep -c 'CfdWorkbench.Core.Tests' <<<"$list")" \
    "$(grep -c 'CfdWorkbench.Analysis.Tests' <<<"$list")" "$(grep -c 'CfdWorkbench.Cli.Tests' <<<"$list")"
}

sample() {   # $1 phase, $2 index
  local tag="$1 $2" before
  before=$(procs)
  CFD_TEST_ONLY=ReadinessGate_SpinningFrame "$exe" --harness --shell-model > "$out/$1-$2-spin.log" 2>&1
  CFD_TEST_ONLY="$subset" "$exe" --harness --readiness > "$out/$1-$2-readiness.log" 2>&1
  local after; after=$(procs)
  grep -h -e '^READINESS-LOAD ' -e '^MEASURE ReadinessGate_SpinningFrame' -e '^FAIL ' -e '^PASS ' -e '^READINESS-MISS ' \
    "$out/$1-$2-spin.log" "$out/$1-$2-readiness.log" | sed "s/^/$tag | /" >> "$out/samples.txt"
  echo "$tag | procs-before $before | procs-after $after" >> "$out/samples.txt"
}

for phase in $phases; do
  case "$phase" in
    idle) for i in $(seq 1 10); do sample idle "$i"; done ;;
    loaded)
      bash tools/run-tests.sh > "$out/run-tests.log" 2>&1 &
      rt=$!
      until tasklist 2>/dev/null | grep -q 'CfdWorkbench.Core.Tests'; do
        kill -0 "$rt" 2>/dev/null || { echo "run-tests ended before Core started" >> "$out/samples.txt"; break; }
        sleep 1
      done
      for i in $(seq 1 10); do sample loaded "$i"; done
      wait "$rt"; echo "run-tests exit $?" >> "$out/samples.txt"
      for i in $(seq 1 10); do sample after "$i"; done ;;
    after) for i in $(seq 1 10); do sample after "$i"; done ;;
  esac
done
echo CALIBRATION-DONE >> "$out/samples.txt"
