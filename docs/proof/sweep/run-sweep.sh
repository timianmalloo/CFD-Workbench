#!/usr/bin/env bash
# Item 25 live: a five-speed sweep of the example wing through main's command line, `studio cmd example --exec "/solve sweep ..."`,
# for T5's queue. Run it again after a stop, a reboot or a crash: it types /solve resume, which skips the speeds that have a result
# and starts the unfinished one from its beginning (no checkpoint resume until FR-071). Five points take about ten hours on 16 ranks.
# Built Release from a checkout of main that has item 25. The study and its runs go to the product runs folder
# (%LOCALAPPDATA%\CFD Workbench\runs\studies\<id>), as Studio's would; the command refuses before the first point if the disk is short.
# Usage (Git bash, from that checkout's root): bash <this script> <out-dir>
#   SPEEDS   the --speeds value, default 10,14,18,22,25 (all at or under 25 kn: no --experiment needed in salt water at 15 C)
#   TRIM     default "--angle 3deg"; "--hold 90kg" holds a load instead
# Machine lease as in docs/proof/fr084-angles/run-cases.sh: with CFDW_LEASE_DIR set, wait until JOIN-HOLD and SOLVER-BUSY are both
# absent, claim SOLVER-BUSY with noclobber, and delete it at the end only if it still holds this script's line.
set -euo pipefail
export MSYS_NO_PATHCONV=1
out="${1:?out-dir}"; mkdir -p "$out"; out="$(cd "$out" && pwd)"
speeds="${SPEEDS:-10,14,18,22,25}"; trim="${TRIM:---angle 3deg}"
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
lease="${CFDW_LEASE_DIR:-}"; mine=""
if [ -s "$out/sweep.json" ] && grep -q '"end": *"Finished"' "$out/sweep.json"; then echo "the sweep has finished, not run again"; exit 0; fi
release() { [ -n "$lease" ] && [ -n "$mine" ] || return 0; [ "$(head -n 1 "$lease/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$lease/SOLVER-BUSY"; mine=""; }
trap release EXIT
if [ -n "$lease" ]; then
  while true; do
    while [ -e "$lease/JOIN-HOLD" ] || [ -e "$lease/SOLVER-BUSY" ]; do echo "machine not free, waiting $(date -Is)"; sleep 600; done
    line="t5-cfd-validation item25-sweep $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then mine="$line"; break; fi
  done
fi
# The first run starts the sweep; every later run goes on with it. "started" is written before the command, so a crash at any
# point leads to a resume, never to a second sweep.
if [ -e "$out/started" ]; then exec_line="/solve resume"; else exec_line="/solve sweep --speeds $speeds $trim --depth 45cm"; date -Is > "$out/started"; fi
echo "start $(date -Is): $exec_line"
status=0
# Exit 0: every speed has a point that passed the convergence check; 6: the sweep paused, stopped or has a gap; 2: refused by name.
"$cli" studio cmd example --exec "$exec_line" --json > "$out/sweep.json" || status=$?
echo "end $(date -Is), exit $status"
"$cli" studio cmd example --exec "/solve status" --json > "$out/status.json" || true
release
exit "$status"
