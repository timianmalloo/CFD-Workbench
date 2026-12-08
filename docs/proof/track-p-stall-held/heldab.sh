#!/usr/bin/env bash
# Track P: alternate built trees run by run under one condition and record, per run, the held and free p95 from the
# MEASURE plan held-drag line, the machine load (GetSystemTimes busy % over the run), the wall time, the fan-out verdict
# and any PROBE stall lines.
#   Q: --perf-ceilings alone.   G: the full Desktop harness (CFD_DESKTOP_SLOTS=10) beside the Core harness (track M2's full.sh).
# usage: heldab.sh <logdir> <label> <Q|G> <n> <name=tree>...   (rows appended to <logdir>/<label>.tsv)
set -uo pipefail
logs=$1; label=$2; cond=$3; n=$4; shift 4
here=$(cd "$(dirname "$0")" && pwd)
core=/d/Projects/CFD-Workbench-perf-frame-stall-held-rise/tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
held_re='held n=([0-9]+) p95 ([0-9.]+) median ([0-9.]+) max ([0-9.]+) \(update median ([0-9.]+), render median ([0-9.]+)\)'
free_re='free n=([0-9]+) p95 ([0-9.]+)'
for ((i = 1; i <= n; i++)); do
  for spec in "$@"; do
    name=${spec%%=*}; tree=${spec#*=}
    log="$logs/$label-$name-$i.log"
    s0=$(python "$here/load.py"); started=$SECONDS
    if [ "$cond" = G ]; then
      (cd /d/Projects/CFD-Workbench-perf-frame-stall-held-rise && "$core" --harness > /dev/null 2>&1) &
      cpid=$!
      (cd "$tree" && CFD_DESKTOP_SLOTS=10 "$exe" --harness > "$log" 2>&1)
      taskkill //F //T //PID "$(cat /proc/$cpid/winpid 2>/dev/null)" > /dev/null 2>&1; kill $cpid 2>/dev/null; wait $cpid 2>/dev/null
    else
      (cd "$tree" && "$exe" --harness --perf-ceilings > "$log" 2>&1)
    fi
    wall=$((SECONDS - started)); s1=$(python "$here/load.py"); load=$(python "$here/load.py" "$s0" "$s1")
    line=$(grep -m1 'MEASURE plan held-drag' "$log")
    held=na; hmed=na; upd=na; rnd=na; free=na
    [[ $line =~ $held_re ]] && { held=${BASH_REMATCH[2]}; hmed=${BASH_REMATCH[3]}; upd=${BASH_REMATCH[5]}; rnd=${BASH_REMATCH[6]}; }
    [[ $line =~ $free_re ]] && free=${BASH_REMATCH[2]}
    fan=$(grep -m1 -oE '^(PASS|FAIL) Fanout_EveryGestureFrameFansOutOnce' "$log" | cut -d' ' -f1); fan=${fan:-none}
    stalls=$(grep -c '^PROBE stall' "$log")
    fails=$(grep -c '^FAIL ' "$log")
    printf '%s\t%s\t%s\t%d\t%s\t%s\t%s\t%s\t%s\t%s\t%d\t%s\t%d\t%d\n' "$label" "$cond" "$name" "$i" "$held" "$hmed" "$upd" "$rnd" "$free" "$load" "$wall" "$fan" "$stalls" "$fails" >> "$logs/$label.tsv"
    echo "$label $cond $name $i: held p95 $held (median $hmed, update $upd, render $rnd) free p95 $free | load $load% | wall ${wall}s | fan-out $fan | stalls $stalls | fails $fails"
  done
done
echo "HELDAB-DONE $label"
