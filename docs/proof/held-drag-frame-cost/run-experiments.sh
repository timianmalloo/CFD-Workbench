#!/usr/bin/env bash
# FU-7 reproduction: build the Desktop tests in Release on branch investigate/held-drag-frame-cost (it carries the
# branch-only FrameProbe), then run T_TC_Perf_PlanHeldDragFrameMeasured once per removal experiment, one after another,
# and summarize. Run from the repo root on a quiet machine. Logs land in .tmp-tests/fu7 (git-ignored).
set -euo pipefail
root=$(git rev-parse --show-toplevel)
out="$root/.tmp-tests/fu7"
mkdir -p "$out"
cd "$root"
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q > "$out/build.log" 2>&1
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
run() {
  local label=$1 skip=$2; shift 2
  env CFD_PROBE_METER=1 CFD_PROBE_SKIP="$skip" CFD_TEST_ONLY=T_TC_Perf_PlanHeldDragFrameMeasured "$@" \
    "$exe" --harness --rounded-tips > "$out/$label.log" 2>&1 || echo "exit $? for $label"
}
run exp-base ""
run exp-tc0 "" DOTNET_TieredCompilation=0
run exp-selstable "selstable"
run exp-showfoil "showfoil"
run exp-surface "surface"
run exp-heldskip "heldskip"
run exp-sel-show-surface "selstable,showfoil,surface"
run exp-all "selstable,surface,heldskip"
python "$root/docs/proof/held-drag-frame-cost/summarize.py" "$out"/exp-*.log
