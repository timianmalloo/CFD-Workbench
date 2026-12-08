#!/usr/bin/env bash
# Track U (D11): each planted control, alone, in the probed fan-out check only.
# usage: ucontrol.sh <logdir> <probe tree> <control>...   (lock sleep spin gc render)
set -uo pipefail
logs=$1; tree=$2; shift 2
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
for control in "$@"; do
  log="$logs/control-$control.log"
  (cd "$tree" && CFD_TEST_ONLY=Fanout_EveryGestureFrameFansOutOnce CFD_U_CONTROL=$control "$exe" --harness > "$log" 2>&1)
  echo "control $control: exit $? stalls $(grep -c '^PROBE stall' "$log") $(grep -m1 -oE '^(PASS|FAIL|SKIP) Fanout_EveryGestureFrameFansOutOnce' "$log")"
done
echo "UCONTROL-DONE"
