#!/usr/bin/env bash
# Live proofs of the Studio console's /solve on the product runs root (%LOCALAPPDATA%\CFD Workbench\cfd-runs, which holds a
# space; FR-112): `studio cmd example --exec "/solve confirm --points <points>"`, salt water at 15 C (the defaults), no runs-folder
# override. Run it from a checkout of main built Release (09dfa318 or later). About 2 h a point on 16 ranks.
# Usage (Git bash, from that checkout's root): bash <this script> <out-dir> <points>      e.g. 18kn@3deg  or  8kn@3deg,18kn@3deg,25kn@3deg
# Writes <out-dir>/console.json (the console's JSON outcome) and <out-dir>/project.cfdw.json (the saved project, never committed:
# its run records carry machine paths). An out-dir whose console.json already holds an outcome is not solved again.
# Machine lease as in docs/proof/fr084-angles/run-cases.sh: with CFDW_LEASE_DIR set, wait until JOIN-HOLD and SOLVER-BUSY are both
# absent, claim SOLVER-BUSY with noclobber, and delete it at the end only if it still holds this script's line.
set -euo pipefail
export MSYS_NO_PATHCONV=1   # Git bash would otherwise rewrite "/solve" into a Windows path (docs/proof/fr082-warm-water)
out="${1:?out-dir}"; points="${2:?points}"
mkdir -p "$out"; out="$(cd "$out" && pwd)"
lease="${CFDW_LEASE_DIR:-}"; mine=""
if [ -s "$out/console.json" ] && grep -q '"commandKind"' "$out/console.json"; then echo "has an outcome, not solved again"; exit 0; fi
release() { [ -n "$lease" ] && [ -n "$mine" ] || return 0; [ "$(head -n 1 "$lease/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$lease/SOLVER-BUSY"; mine=""; }
trap release EXIT
if [ -n "$lease" ]; then
  while true; do
    while [ -e "$lease/JOIN-HOLD" ] || [ -e "$lease/SOLVER-BUSY" ]; do echo "machine not free, waiting $(date -Is)"; sleep 600; done
    line="t5-cfd-validation console $points $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then mine="$line"; break; fi
  done
fi
echo "start $(date -Is)"
status=0
src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe studio cmd example --exec "/solve confirm --points $points" \
  --out "$(cygpath -w "$out/project.cfdw.json")" --json > "$out/console.json" 2> "$out/console.err" || status=$?
echo "end $(date -Is), exit $status"
release
