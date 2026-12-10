#!/usr/bin/env bash
# Track E10 (Ruling 324): build Release, then run the rows this track added or changed and every out-of-process live-region row,
# each with the cold listener unless the row is a walk-first double-read twin (it prints why=).
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
CFD_TEST_ONLY=PlanProbe_ "$exe" --harness --plan-canvas
CFD_TEST_ONLY=LiveRegionVerdict_,LiveRegionNotification_,UiaOutOfProcess_Notification_ "$exe" --harness --uia-probe
CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_ "$exe" --harness --uia-probe
python tools/check-live-regions.py
