#!/usr/bin/env bash
# Track M: reproduce one tree's evidence, Release, alone on the machine. Logs go to <out>, never .tmp-tests/ (run-tests.sh
# deletes it). Usage: measure.sh <tree> <out> [perf runs=3]
#   1. the count check T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged, with the byte-identical capture (CFD_PANE_CAPTURE);
#   2. n quiet --perf-ceilings runs (the held-drag frame check alone), with free and held p95 and median per run.
# Compare two trees' captures with compare.py (the one wall-clock text, "display points in N ms", is masked and counted).
set -uo pipefail
tree=$1
out=$2
runs=${3:-3}
mkdir -p "$out"
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
commit=$(git -C "$tree" rev-parse --short HEAD)
cd "$tree" || exit 2
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q > "$out/build-$commit.log" 2>&1 || { echo "BUILD FAILED"; exit 1; }
CFD_PANE_CAPTURE="$out/capture-$commit.txt" CFD_TEST_ONLY=T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged \
  "$exe" --harness --rounded-tips > "$out/count-$commit.log" 2>&1
grep -E '^(PASS|FAIL)|MEASURE moving-drag' "$out/count-$commit.log" | cut -c1-600
for i in $(seq 1 "$runs"); do
  log="$out/perf-$commit-$i.log"
  "$exe" --harness --perf-ceilings > "$log" 2>&1
  echo "$commit run $i exit $? | $(grep -o 'free n=[0-9]* p95 [0-9.]* median [0-9.]*' "$log" | head -1) | $(grep -o 'held n=[0-9]* p95 [0-9.]* median [0-9.]*' "$log" | head -1)"
done
