#!/usr/bin/env bash
# Reproduces track R's live Desktop run: the real Run button, the production substrate factory, the root 2D-section case
# (Ruling 317) at 7 m/s and 3 degrees in sea water at 15 C, in the WSL2 distro cfdw-openfoam2512-arm64. One rank.
# Needs: Windows, Solver setup's survey listing the distro, a display. Solver output goes under .tmp-cfd/ (git-ignored).
# Usage: bash docs/proof/w6d-run-from-product/run-live.sh [log-file]
set -euo pipefail
cd "$(dirname "$0")/../../.."
log="${1:-.tmp-cfd/r-live.log}"
mkdir -p .tmp-cfd/r-live
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q -nologo
CFDW_LIVE_WSL_SMOKE=1 CFDW_LIVE_RUNS_ROOT="$(pwd -W 2>/dev/null || pwd)/.tmp-cfd/r-live" CFD_TEST_ONLY=RunFromProduct_LiveWsl \
  tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --wave10-ui > "$log" 2>&1
grep -E "^(PASS|FAIL)|LIVE-RUN" "$log"
