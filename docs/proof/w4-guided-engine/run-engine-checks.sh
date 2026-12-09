#!/usr/bin/env bash
# Reproduces track D2's (W4 guided engine) checks: builds Release once, then runs the Guided* checks of Core and Analysis.
# Usage: bash docs/proof/w4-guided-engine/run-engine-checks.sh [log-dir]   (from the repo root; Git bash or WSL; never .tmp-tests/)
set -euo pipefail
LOG_DIR="${1:-${TMP:-/tmp}}"
mkdir -p "$LOG_DIR"
dotnet build CFDWorkbench.slnx -c Release -v q -nologo
status=0
CFD_TEST_ONLY=Guided tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > "$LOG_DIR/guided-core.log" 2>&1 || status=1
CFD_TEST_ONLY=Guided tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > "$LOG_DIR/guided-analysis.log" 2>&1 || status=1
grep -hE '^(PASS|FAIL|SKIP) ' "$LOG_DIR/guided-core.log" "$LOG_DIR/guided-analysis.log" || true
exit "$status"
