#!/usr/bin/env bash
# Track E5 (Ruling 318): build Release, then run every out-of-process live-region row.
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q
CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_ tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --uia-probe
python tools/check-live-regions.py
