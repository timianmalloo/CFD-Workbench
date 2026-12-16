#!/usr/bin/env bash
# FR-082 through main's command line: the example wing at 3 deg and 25 knots in salt water at 25 C, `cfd-run run --water-temp 25`,
# with its own runs folder (no space in the path; see the README). Run it from a checkout of main that has --water-temp (6b815ba6 or
# later), built Release. About 2.5 h on 16 ranks; run nothing heavy beside it.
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
    line="t5-cfd-validation fr082-cli $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then mine="$line"; break; fi
  done
fi
mkdir -p "$out/runs"
echo "start $(date -Is)"
status=0
src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe cfd-run run example --out "$(cygpath -w "$out/case.cfdw.json")" \
  --runs "$(cygpath -w "$out/runs")" --mesher structured --speed 12.861111 --alpha 3 --water salt --water-temp 25 --json \
  > "$out/run.json" || status=$?
echo "end $(date -Is), exit $status"
release
