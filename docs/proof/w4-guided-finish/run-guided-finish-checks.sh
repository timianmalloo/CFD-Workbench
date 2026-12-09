#!/usr/bin/env bash
# Track E4 proof: build the Desktop tests in Release once, then run E4's checks: the section overlay and the trend
# (--wave11-ai) and the out-of-process screen-reader reads (--uia-probe).
# usage: bash docs/proof/w4-guided-finish/run-guided-finish-checks.sh
set -uo pipefail
cd "$(dirname "$0")/../../.." || exit 2
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q || exit $?
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
CFD_TEST_ONLY="GuidedDesktop_GAI06a,GuidedDesktop_GAI07a,GuidedDesktop_Fr038_Trend" "$exe" --harness --wave11-ai
ai=$?
CFD_TEST_ONLY="UiaOutOfProcess_Guided" "$exe" --harness --uia-probe
uia=$?
echo "wave11-ai exit $ai, uia-probe exit $uia"
[ "$ai" -eq 0 ] && [ "$uia" -eq 0 ]
