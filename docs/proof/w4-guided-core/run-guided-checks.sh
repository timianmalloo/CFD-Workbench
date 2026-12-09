#!/usr/bin/env bash
# Reproduces track D's (W4 guided core) checks: builds Release once, then runs the Guided* checks of Core and Analysis.
# Usage: bash docs/proof/w4-guided-core/run-guided-checks.sh   (from the repo root; Git bash or WSL)
set -euo pipefail
dotnet build CFDWorkbench.slnx -c Release -v q -nologo
mkdir -p .tmp-tests
status=0
CFD_TEST_ONLY=Guided tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > .tmp-tests/guided-core.log 2>&1 || status=1
CFD_TEST_ONLY=Guided tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > .tmp-tests/guided-analysis.log 2>&1 || status=1
grep -hE '^(PASS|FAIL|SKIP) ' .tmp-tests/guided-core.log .tmp-tests/guided-analysis.log
exit "$status"
