#!/usr/bin/env bash
# Track E9 (Ruling 323): build Release, then run the notification spike rows and every out-of-process live-region row.
# The spike: UiaOutOfProcess_Notification_ColdWindowListener (the window element from its HWND, no walk) and _DesktopListener
# (the desktop root, the window untouched) each print one INFO reader-notification line.
set -euo pipefail
cd "$(dirname "$0")/../../.."
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
CFD_TEST_ONLY=UiaOutOfProcess_Notification_ "$exe" --harness --uia-probe
CFD_TEST_ONLY=UiaOutOfProcess_LiveRegion_ "$exe" --harness --uia-probe
python tools/check-live-regions.py
