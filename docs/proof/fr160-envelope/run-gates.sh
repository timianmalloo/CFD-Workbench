#!/usr/bin/env bash
# FR-160 gates: Release build, then the Core harness's StructuredWingMesh checks (node pins at 1.40/1.25/1.15 um, derived pins,
# first-cell rule) and the whole Analysis harness (mesh hashes, envelope corners, architecture). Logs go to .tmp-cfd/.
set -uo pipefail
cd "$(dirname "$0")/../../.."
dotnet build tests/CfdWorkbench.Core.Tests -c Release -v q -nologo > .tmp-cfd/build-core.log 2>&1
core_build=$?
dotnet build tests/CfdWorkbench.Analysis.Tests -c Release -v q -nologo > .tmp-cfd/build-analysis.log 2>&1
analysis_build=$?
echo "build core $core_build analysis $analysis_build"
CFD_TEST_ONLY=StructuredWingMesh tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > .tmp-cfd/core-swm.log 2>&1
core=$?
tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > .tmp-cfd/analysis.log 2>&1
analysis=$?
echo "core harness $core: $(grep -c '^PASS' .tmp-cfd/core-swm.log) PASS, $(grep -c '^FAIL' .tmp-cfd/core-swm.log) FAIL, $(grep -c '^SKIP' .tmp-cfd/core-swm.log) SKIP"
echo "analysis harness $analysis: $(grep -c '^PASS' .tmp-cfd/analysis.log) PASS, $(grep -c '^FAIL' .tmp-cfd/analysis.log) FAIL, $(grep -c '^SKIP' .tmp-cfd/analysis.log) SKIP"
grep '^FAIL' .tmp-cfd/core-swm.log .tmp-cfd/analysis.log
grep -E 'MeshHash|FirstLayerHeight|ArchitectureTests|Architecture' .tmp-cfd/analysis.log | grep -E '^(PASS|FAIL)' | head -20
