#!/usr/bin/env bash
# measure.sh <tag> (X_OUT=<scratch folder>) : clean Release build, the Core allocation check, 3 quiet perf runs (probe off), then the probe build,
# 3 probe-on GC runs and one attribution run, then revert the probe. Logs go to the track-x scratch folder.
set -u
S="${X_OUT:?set X_OUT to the scratch folder that holds probe-apply.py and EstProbe.cs}"
R="$(cd "$(dirname "$0")/../../.." && pwd -P)"
tag="$1"
cd "$R" || exit 2
git diff --quiet || { echo "tree not clean"; exit 2; }
dotnet build CFDWorkbench.slnx -c Release -v q -nologo > "$S/build-$tag.log" 2>&1 || { grep -E " error " "$S/build-$tag.log" | sort -u | head; exit 3; }
CFD_TEST_ONLY=WingEstimates_SquaredChord_AllocatesNoBasisJets tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > "$S/$tag-core.log" 2>&1
echo "core exit $?: $(grep -E '^(PASS|FAIL)|MEASURE estimates' "$S/$tag-core.log" | tr '\n' ' ')"
S_OUT="$S" bash docs/proof/track-s-planform-broadcast/alone.sh "$tag-perf" 3 "" --perf-ceilings | grep -E "^== |MEASURE plan" | cut -c1-260
python "$S/probe-apply.py" "$R" || exit 4
dotnet build tests/CfdWorkbench.Desktop.Tests -c Release -v q -nologo > "$S/build-$tag-probe.log" 2>&1 || { grep -E " error " "$S/build-$tag-probe.log" | sort -u | head; exit 5; }
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
for i in 1 2 3; do
  CFD_FRAME_PROBE=1 CFD_TEST_ONLY=T_TC_Perf_PlanHeldDragFrameMeasured "$exe" --harness --perf-ceilings > "$S/$tag-gc-$i.log" 2>&1
  echo "gc run $i exit $?, free frames $(grep -c 'PROBE-FRAME held=0' "$S/$tag-gc-$i.log")"
done
CFD_EST_PROBE=1 CFD_FRAME_PROBE=1 CFD_TEST_ONLY=T_TC_Perf_PlanHeldDragFrameMeasured "$exe" --harness --perf-ceilings > "$S/$tag-attrib.log" 2>&1
echo "attrib exit $?"
git diff > "$S/probe-x.patch"
git checkout -- src tests
rm -f src/CfdWorkbench.Desktop/FrameProbe.cs src/CfdWorkbench.Core/EstProbe.cs
git status --short
python "$R/docs/proof/track-x-estimates-allocation/attrib.py" "$S/$tag-attrib.log"
