#!/usr/bin/env bash
# MS r6, experiment 1: ONE solve of the second wing on one mesh, through the product pipeline of the grid study's own code (7b8f4d62).
#   bash docs/proof/ms-r6-cancellation/run.sh <out dir> <wing> <coarse|medium|fine> [--dry]
# One call is one piece of work and holds SOLVER-BUSY for as long as it runs. It starts at once or not at all: with JOIN-HOLD,
# JOIN-PENDING or another SOLVER-BUSY it exits 75 and changes nothing, so the Runner chooses the window.
# The judge decides if this solve may start (exit 3: refused, with a name) and writes the outcome of every ended solve into series.csv;
# only GO ON lets the next one start. A solve that is stopped is lost: the command line has no resume, and it leaves no line.
# --dry meets every refusal of a real start, with the same exit, and then prints the settings and the command.
# CFDW_CLI_ROOT: a Release build of 7b8f4d62; CFDW_LOCKS: the folder of the locks.
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out dir}"; wing="${2:?wing}"; level="${3:?level}"; dry="${4:-}"
here=docs/proof/ms-r6-cancellation; pin=7b8f4d6256e016fbc6981400baf78d7d02c81437
root="${CFDW_CLI_ROOT:?a Release build of 7b8f4d62}"; locks="${CFDW_LOCKS:?the folder of the locks}"
[ -z "$dry" ] || [ "$dry" = --dry ] || { echo "--dry or nothing"; exit 2; }
case "$level" in coarse) refine=1 ;; medium) refine=1.15 ;; fine) refine=1.3225 ;; *) echo "level?"; exit 2 ;; esac
foil="$PWD/$here/$wing.foil"
cli="$root/src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe"
[ -f "$foil" ] && [ -x "$cli" ] && [ -d "$locks" ] || { echo "no wing, no command line or no folder of the locks"; exit 2; }
py -3.15 -B "$here/program.py" "$root" "$pin"
mkdir -p "$out"; out="$(cd "$out" && pwd)"; dir="$out/$wing-$level"
still_to_solve() {
  py -3.15 -B "$here/judge.py" may "$wing" "$level" || exit $?
  [ ! -e "$dir/run.json" ] || { echo "$wing $level ended and was not judged: py -3.15 $here/judge.py close $wing $level <its folder> $(cat "$dir/exit")"; exit 4; }
}
still_to_solve
command=("$cli" cfd-run run "$(cygpath -w "$foil")" --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" --mesher structured
  --speed 7.0 --alpha 3 --water salt --water-temp 15 --refine "$refine" --cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000 --json)
free="$(df -k --output=avail "$out" | tail -1)"; [ "$free" -gt 31457280 ] || { echo "less than 30 GB free"; exit 2; }
for lock in JOIN-HOLD JOIN-PENDING SOLVER-BUSY; do [ ! -e "$locks/$lock" ] || { echo "$lock stands: $(head -1 "$locks/$lock")"; exit 75; }; done
if [ "$dry" = --dry ]; then
  echo "left to the program: first cell centre 1.40 um over the refinement; 16 ranks; Spalart-Allmaras, fully turbulent; the first OpenFOAM 2512 distribution that it finds"
  printf '%q ' "${command[@]}"; echo; exit 0
fi
mine="ms-r6 $wing-$level $(date -Is)"
(set -o noclobber; echo "$mine" > "$locks/SOLVER-BUSY") 2>/dev/null || { echo "another solve was faster"; exit 75; }
trap '[ "$(head -1 "$locks/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$locks/SOLVER-BUSY"' EXIT
for lock in JOIN-HOLD JOIN-PENDING; do [ ! -e "$locks/$lock" ] || { echo "$lock came first"; exit 75; }; done
still_to_solve  # again: another call may have solved it between the first look and the lock
[ ! -e "$dir" ] || mv "$dir" "$dir.dead-$(date +%Y%m%d-%H%M%S)"
mkdir -p "$dir/runs"
echo "$wing $level: start $(date -Is)"
status=0; "${command[@]}" > "$dir/run.json.part" || status=$?
echo "$status" > "$dir/exit"; mv "$dir/run.json.part" "$dir/run.json"
echo "$wing $level: end $(date -Is), exit $status"
py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "no y+ sample"
py -3.15 -B "$here/judge.py" close "$wing" "$level" "$(cygpath -w "$dir")" "$status"
