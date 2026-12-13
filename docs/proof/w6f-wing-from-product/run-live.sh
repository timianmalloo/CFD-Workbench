#!/usr/bin/env bash
# The 3D wing from the real Run button (FR-057's case at 7 m/s and 3 degrees, sea water at 15 C): one run cancelled while its
# 16 ranks solve, then one run to its end. Takes hours. Needs Windows, the WSL2 distro cfdw-openfoam2512-arm64, a display.
# Solver output goes under .tmp-cfd/ (git-ignored). Usage: bash docs/proof/w6f-wing-from-product/run-live.sh [log-file]
set -euo pipefail
cd "$(dirname "$0")/../../.."
log="${1:-.tmp-cfd/wing-live.log}"
mkdir -p .tmp-cfd/wing-live
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q -nologo
rm -rf .tmp-cfd/wing-live-bin   # a copy, so a later build cannot touch the running check
cp -r tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0 .tmp-cfd/wing-live-bin
CFDW_LIVE_WSL_WING=1 CFDW_LIVE_RUNS_ROOT="$(pwd -W 2>/dev/null || pwd)/.tmp-cfd/wing-live" CFD_TEST_ONLY=RunFromProduct_LiveWing \
  .tmp-cfd/wing-live-bin/CfdWorkbench.Desktop.Tests.exe --harness --wave10-ui > "$log" 2>&1
grep -E "^(PASS|FAIL)|LIVE-WING" "$log"
