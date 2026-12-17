#!/usr/bin/env bash
# Ruling 343 item 2: the example wing at 30 knots and 6 degrees in salt water at 15 C (thin first cell), through main's command line
# with its own runs folder. Run it from a checkout of main built Release (09dfa318 or later). About 2 h on 16 ranks.
# Usage (Git bash, from that checkout's root): bash <this script> <out-dir>
# Machine lease as in docs/proof/fr084-angles/run-cases.sh: with CFDW_LEASE_DIR set, wait until JOIN-HOLD and SOLVER-BUSY are both
# absent, claim SOLVER-BUSY with noclobber, and delete it at the end only if it still holds this script's line.
# A run.json that already holds a run id is not solved again.
set -euo pipefail
export MSYS_NO_PATHCONV=1
out="${1:?out-dir}"; mkdir -p "$out"; out="$(cd "$out" && pwd)"
lease="${CFDW_LEASE_DIR:-}"; mine=""
if [ -s "$out/run.json" ] && grep -q '"runId"' "$out/run.json"; then echo "has a result, not solved again"; exit 0; fi
release() { [ -n "$lease" ] && [ -n "$mine" ] || return 0; [ "$(head -n 1 "$lease/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$lease/SOLVER-BUSY"; mine=""; }
trap release EXIT
if [ -n "$lease" ]; then
  while true; do
    while [ -e "$lease/JOIN-HOLD" ] || [ -e "$lease/SOLVER-BUSY" ]; do echo "machine not free, waiting $(date -Is)"; sleep 600; done
    line="t5-cfd-validation r343 $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then mine="$line"; break; fi
  done
fi
mkdir -p "$out/runs"
echo "start $(date -Is)"
status=0
src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe cfd-run run example --out "$(cygpath -w "$out/case.cfdw.json")" \
  --runs "$(cygpath -w "$out/runs")" --mesher structured --speed 15.433333 --alpha 6 --water salt --water-temp 15 --json \
  > "$out/run.json" || status=$?
echo "end $(date -Is), exit $status"
release
