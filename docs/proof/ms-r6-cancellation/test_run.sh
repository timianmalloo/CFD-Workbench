#!/usr/bin/env bash
# run.sh is broken off (kill -9) at two places and started again, in the same and in another folder. Solves nothing: a copy of the study
# in a scratch folder, with stand-ins for the program and its check.     bash docs/proof/ms-r6-cancellation/test_run.sh
#   ended      the program has ended and its exit is not written yet
#   published  exit and record are written, and the judge has not closed the level
#   stopped    the program itself was killed and left nothing
set -u
here="$(cd "$(dirname "$0")" && pwd)"; proof="$(dirname "$here")"; scratch="$(mktemp -d)"; failed=0
trap 'rm -rf "$scratch"' EXIT
export PYTHONDONTWRITEBYTECODE=1 RUN_LOG="$scratch/ran" REAL_PY
REAL_PY="$(command -v py)"
say() { if [ "$2" = "$3" ]; then echo "PASS $1: $2"; else echo "FAIL $1: $2, wanted $3"; failed=1; fi; }

for place in ended published stopped; do for again in same other; do
  root="$scratch/$place-$again"; study="$root/docs/proof/ms-r6-cancellation"; bin="$root/src/CfdWorkbench.Cli/bin/Release/net10.0"
  mkdir -p "$study" "$bin" "$root/shim" "$root/locks" "$root/docs/proof/fr077-speed-range" "$root/docs/proof/fr084-angles"
  cp "$here"/*.py "$here"/*.sh "$here"/*.tsv "$here"/*.foil "$study/"; cp "$proof/fr084-angles/summary.py" "$root/docs/proof/fr084-angles/"
  head -4 "$here/results.csv" > "$study/results.csv"; head -1 "$here/series.csv" > "$study/series.csv"
  echo > "$root/docs/proof/fr077-speed-range/y-plus.py"
  printf '%s\n' 'class Refused(Exception):' '    def __str__(self):' '        return f"{self.args[0]}: {self.args[1]}"' > "$study/program.py"
  # The program: writes what the product writes. Its parent is the run.sh that started it.
  cat "$here/test_program.txt" > "$bin/CfdWorkbench.Cli.exe"
  printf '%s\n' '#!/bin/bash' 'case "$*" in *"judge.py close"*) [ "$PLACE" != published ] || { kill -9 $PPID; exit 1; } ;; esac' 'exec "$REAL_PY" "$@"' > "$root/shim/py"
  chmod +x "$bin/CfdWorkbench.Cli.exe" "$root/shim/py"
  start() { PLACE="$1" STUDY="$study" PATH="$(cygpath -u "$root/shim"):$PATH" CFDW_CLI_ROOT="$root" CFDW_LOCKS="$root/locks" bash "$study/run.sh" "$root/$2" wider-root coarse > "$root/log" 2>&1; }
  : > "$RUN_LOG"
  start "$place" runs; rm -f "$root/locks/SOLVER-BUSY"
  [ "$again" = same ] && next=runs || next=elsewhere
  start none "$next"; code=$?
  say "$place, again in the $again folder: runs of the program, exit, name" "$(wc -l < "$RUN_LOG") $code $(grep -o 'REFUSED [A-Z-]*' "$root/log" | head -1)" "1 3 REFUSED LEVEL-OPEN"
  say "$place: the message names how to close it" "$(grep -c 'judge.py close wider-root coarse runs/wider-root-coarse' "$root/log")" 1
  # Closed by the command of the message, from the files that are there.
  (cd "$root" && "$REAL_PY" -3.15 docs/proof/ms-r6-cancellation/judge.py close wider-root coarse runs/wider-root-coarse) > "$root/log" 2>&1
  end="$(tail -1 "$study/series.csv" | cut -d, -f5)"
  if [ "$place" = stopped ]; then
    say "stopped: not closed without the word" "$(grep -o 'REFUSED [A-Z-]*' "$root/log") $end" "REFUSED NOTHING-FINISHED OPEN"
    (cd "$root" && "$REAL_PY" -3.15 docs/proof/ms-r6-cancellation/judge.py close wider-root coarse runs/wider-root-coarse --stopped) > "$root/log" 2>&1
    start none "$next"; code=$?
    say "stopped: with the word it is solved again" "$(wc -l < "$RUN_LOG") $code $(tail -1 "$study/series.csv" | cut -d, -f5)" "2 0 GO ON"
  else
    say "$place: closed from the finished files" "$end, $(grep -c '^wider-root' "$study/results.csv") run" "GO ON, 1 run"
    (cd "$root" && "$REAL_PY" -3.15 docs/proof/ms-r6-cancellation/judge.py close wider-root coarse runs/wider-root-coarse --stopped) > "$root/log" 2>&1
    say "$place: closed once" "$(grep -o 'REFUSED [A-Z-]*' "$root/log")" "REFUSED NOT-OPEN"
  fi
done; done
[ "$failed" = 0 ] && echo "ALL PASS" || echo "FAILED"
exit "$failed"
