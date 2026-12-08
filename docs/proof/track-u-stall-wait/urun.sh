#!/usr/bin/env bash
# Track U: track P's gate-shaped (G) run of a probed tree, repeated until <stalls> PROBE stall lines or <runs> runs.
# G = the full Desktop harness (CFD_DESKTOP_SLOTS=10) beside the Core harness of this tree. Load from P's load.py.
# usage: urun.sh <logdir> <label> <probe tree> <runs> [stalls]   (rows appended to <logdir>/<label>.tsv)
set -uo pipefail
logs=$1; label=$2; tree=$3; runs=$4; want=${5:-5}
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../../.." && pwd)
load="$repo/docs/proof/track-p-stall-held/load.py"
core="$repo/tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe"
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
[ -x "$core" ] || { echo "NO CORE HARNESS $core"; exit 3; }
total=0
for ((r = 1; r <= runs && total < want; r++)); do
  log="$logs/$label-$r.log"
  s0=$(python "$load"); started=$SECONDS
  (cd "$repo" && "$core" --harness > /dev/null 2>&1) &
  cpid=$!
  (cd "$tree" && CFD_DESKTOP_SLOTS=10 "$exe" --harness > "$log" 2>&1)
  taskkill //F //T //PID "$(cat /proc/$cpid/winpid 2>/dev/null)" > /dev/null 2>&1; kill $cpid 2>/dev/null; wait $cpid 2>/dev/null
  wall=$((SECONDS - started)); s1=$(python "$load"); busy=$(python "$load" "$s0" "$s1")
  fan=$(grep -m1 -oE '^(PASS|FAIL) Fanout_EveryGestureFrameFansOutOnce' "$log" | cut -d' ' -f1); fan=${fan:-none}
  stalls=$(grep -c '^PROBE stall' "$log"); fails=$(grep -c '^FAIL ' "$log")
  total=$((total + stalls))
  printf '%s\t%d\t%s\t%d\t%s\t%d\t%d\n' "$label" "$r" "$busy" "$wall" "$fan" "$stalls" "$fails" >> "$logs/$label.tsv"
  echo "$label run $r: load $busy% wall ${wall}s fan-out $fan stalls $stalls (total $total) fails $fails"
done
echo "URUN-DONE $label runs $((r - 1)) stalls $total"
