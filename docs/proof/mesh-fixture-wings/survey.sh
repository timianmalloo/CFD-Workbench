#!/usr/bin/env bash
# survey.sh <out folder> <first cells in um> <wing>...: one in-process mesh survey a wing, each kept in its own file, so a stopped run goes on
# where it was. Meshes only: no solver, no WSL. Needs the Release build of the Core tests. HEAVY may hold the command that takes a slot.
set -u
out=${1:?out folder}; cells=${2:?first cells}; shift 2
cd "$(dirname "$0")/../../.." || exit 2
mkdir -p "$out"; rc=0
for wing in "$@"; do
  file="$out/$(basename "$wing" .foil)-${cells//,/_}.log"
  grep -q '^SURVEY-COUNT' "$file" 2>/dev/null && { echo "kept $wing"; continue; }
  CFDW_MESH_SURVEY="$cells" CFDW_MESH_SURVEY_WINGS="$wing" CFD_TEST_ONLY=StructuredWingMesh_Survey \
    ${HEAVY:-} tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > "$file" 2>&1
  code=$?; echo "$wing exit $code"; [ $code -eq 0 ] || rc=1
done
exit $rc
