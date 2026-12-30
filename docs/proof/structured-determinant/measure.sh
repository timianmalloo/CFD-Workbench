#!/usr/bin/env bash
# measure.sh <out file>: the determinants of every pinned mesh and of the published meshes no pin holds (README.md, section 3).
# Builds the Core tests in Release and runs their mesh checks with the opt-in report. No solver, no WSL; needs about 16 GB of memory.
set -euo pipefail
out=${1:?usage: measure.sh <out file>}
cd "$(dirname "$0")/../../.."
dotnet build tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj -c Release -nologo -v q
CFDW_MESH_SURVEY=determinant CFD_TEST_ONLY=Structured tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > "$out"
grep -E '^(DET-|FAIL|SUBSET)' "$out"
