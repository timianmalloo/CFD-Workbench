#!/usr/bin/env bash
# MS r6, experiment 1: ONE solve of the second wing on one mesh, through the product pipeline of the grid study's own code (7b8f4d62).
#   bash docs/proof/ms-r6-cancellation/run.sh <out dir> <wing> <coarse|medium|fine> [--dry]
# One call is one piece of work and holds SOLVER-BUSY for as long as it runs. It starts at once or not at all: with JOIN-HOLD,
# JOIN-PENDING or another SOLVER-BUSY it exits 75 and changes nothing, so the Runner chooses the window.
# A finished solve is kept (<out dir>/<wing>-<level>/run.json) and never run again. A solve that is stopped is lost: the command
# line has no resume. --dry checks everything and prints the command.
# CFDW_CLI_ROOT: a Release build of 7b8f4d62; CFDW_LOCKS: the folder of the locks.
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out dir}"; wing="${2:?wing}"; level="${3:?level}"; dry="${4:-}"
root="${CFDW_CLI_ROOT:?a Release build of 7b8f4d62}"; locks="${CFDW_LOCKS:?the folder of the locks}"
case "$level" in coarse) refine=1 ;; medium) refine=1.15 ;; fine) refine=1.3225 ;; *) echo "level?"; exit 2 ;; esac
foil="$PWD/docs/proof/ms-r6-cancellation/$wing.foil"
cli="$root/src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe"
[ -f "$foil" ] && [ -x "$cli" ] || { echo "no wing or no command line"; exit 2; }
[ "$(git -C "$root" rev-parse --short=8 HEAD)" = 7b8f4d62 ] && [ -z "$(git -C "$root" status --porcelain -- src)" ] || { echo "the command line is not that of 7b8f4d62"; exit 2; }
case "$level" in medium) before=coarse ;; fine) before=medium ;; *) before="" ;; esac
mkdir -p "$out"; out="$(cd "$out" && pwd)"; dir="$out/$wing-$level"
[ -z "$before" ] || [ -s "$out/$wing-$before/run.json" ] || [ "$dry" = --dry ] || { echo "$before comes first"; exit 2; }
if [ -s "$dir/run.json" ] && grep -q '"runId"' "$dir/run.json"; then echo "$wing $level: has a result, not solved again"; exit 0; fi
command=("$cli" cfd-run run "$(cygpath -w "$foil")" --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" --mesher structured
  --speed 7.0 --alpha 3 --refine "$refine" --cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000 --json)
free="$(df -k --output=avail "$out" | tail -1)"; [ "$free" -gt 31457280 ] || { echo "less than 30 GB free"; exit 2; }
for lock in JOIN-HOLD JOIN-PENDING SOLVER-BUSY; do
  [ ! -e "$locks/$lock" ] || { echo "$lock stands: $(head -1 "$locks/$lock")"; [ "$dry" = --dry ] || exit 75; }
done
if [ "$dry" = --dry ]; then printf '%q ' "${command[@]}"; echo; exit 0; fi
mine="ms-r6 $wing-$level $(date -Is)"
(set -o noclobber; echo "$mine" > "$locks/SOLVER-BUSY") 2>/dev/null || { echo "another solve was faster"; exit 75; }
trap '[ "$(head -1 "$locks/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$locks/SOLVER-BUSY"' EXIT
for lock in JOIN-HOLD JOIN-PENDING; do [ ! -e "$locks/$lock" ] || { echo "$lock came first"; exit 75; }; done
[ ! -e "$dir" ] || mv "$dir" "$dir.dead-$(date +%Y%m%d-%H%M%S)"
mkdir -p "$dir/runs"
echo "$wing $level: start $(date -Is)"
status=0; "${command[@]}" > "$dir/run.json" || status=$?
echo "$wing $level: end $(date -Is), exit $status"
[ "$status" = 0 ] || exit "$status"
py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "no y+ sample"
py -3.15 docs/proof/ms-r6-cancellation/judge.py add "$wing" "$level" "$(cygpath -w "$dir")"
py -3.15 docs/proof/ms-r6-cancellation/judge.py "$wing"
