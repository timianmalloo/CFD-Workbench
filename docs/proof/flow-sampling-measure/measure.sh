#!/usr/bin/env bash
# Measures the velocity sampling step alone (Ruling 334, item 2 of track T4b): the product's own step (FlowFieldSampling +
# LocalCfdRunSubstrate SampleFlow) on a copy of the converged 30-knot run 8c31ebd5, then the reduction into the flow bundle.
# Prints the check's MEASURE line. Run from the repo root in Git bash, after a Release build, with nothing else on the machine.
#
#   bash docs/proof/flow-sampling-measure/measure.sh <run 8c31ebd5's case folder> [<scratch folder>]
#
# The case folder is only read (copied); the step writes into the copy. The machine lease (Ruling 333) is held while it runs and
# released on any exit.
set -euo pipefail
source_case=${1:?the case folder of run 8c31ebd5 (runs/runs/1cab2109...)}
scratch=${2:-.tmp-cfd/m8c31}
lease_dir=${CFDW_LEASE_DIR:-D:/Projects/CFD-Workbench/.tmp-cfd}
busy="$lease_dir/SOLVER-BUSY"
hold="$lease_dir/JOIN-HOLD"

# CFDW_JOIN_HOLD_WAIVED=1: the coordinator holding JOIN-HOLD has let this one measurement go first (2026-12-15).
if [ -e "$busy" ] || { [ -e "$hold" ] && [ "${CFDW_JOIN_HOLD_WAIVED:-0}" != 1 ]; }; then
  echo "the machine is leased: $(cat "$busy" "$hold" 2>/dev/null)" >&2
  exit 2
fi
owner="t4b-flow-sampling $(date -u +%FT%TZ) sampling-measure"
echo "$owner" > "$busy"
# Release only our own line: a lease another owner wrote since is left alone.
trap 'if [ "$(cat "$busy" 2>/dev/null)" = "$owner" ]; then rm -f "$busy"; fi' EXIT

case_copy="$scratch/case"
if [ ! -d "$case_copy" ]; then
  mkdir -p "$scratch"
  cp -r "$source_case" "$case_copy"
fi
rm -rf "$case_copy/postProcessing/flowField" "$case_copy/flow" "$case_copy/system/flowFieldSample"

log="$scratch/measure.log"
status=0
CFD_TEST_ONLY=FlowSample_Live CFDW_FLOW_SAMPLE_CASE_8C31="$(cd "$case_copy" && pwd -W)" \
  tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > "$log" 2>&1 || status=$?
grep -E '^(PASS|FAIL|MEASURE)' "$log" || true
exit $status
