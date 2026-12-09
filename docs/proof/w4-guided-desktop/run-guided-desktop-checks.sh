#!/usr/bin/env bash
# Track E proof: build the Desktop tests in Release once, then run the --wave11-ai suite filtered to track E's checks.
# usage: bash docs/proof/w4-guided-desktop/run-guided-desktop-checks.sh [filter]   (default filter: GuidedE_,GuidedDesktop_)
set -uo pipefail
cd "$(dirname "$0")/../../.." || exit 2
filter="${1:-GuidedE_,GuidedDesktop_}"
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q || exit $?
CFD_TEST_ONLY="$filter" tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --wave11-ai
