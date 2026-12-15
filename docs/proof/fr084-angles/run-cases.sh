#!/usr/bin/env bash
# The T5 validation runs of the 3D wing (FR-084 angles, FR-082 warm water, FR-086 grid study), one at a time, through the product
# pipeline: `cfd-run run --mesher structured` for 15 C, and docs/proof/fr082-warm-water/warm-run.cs (the same pipeline service, with
# the water temperature the command line does not take) for another temperature. 2 to 12 h each on 16 ranks; run nothing heavy beside.
#
# A case whose run.json already holds a run id is skipped (its y+ is read again), so a dead session loses no finished solve. A case
# with an empty or partial run.json is moved aside to <name>.dead-<time> and run again.
#
# Machine lease (optional): with CFDW_LEASE_DIR set, the script waits while $CFDW_LEASE_DIR/JOIN-HOLD exists (checked every 10 min),
# then keeps $CFDW_LEASE_DIR/SOLVER-BUSY holding the case name and start time for exactly as long as the solve runs.
#
# The cases stay under the output folder (git-ignored .tmp-cfd by default) and are never committed: they carry the host name.
# Usage (Git bash, repo root or anywhere): bash docs/proof/fr084-angles/run-cases.sh <out-dir> <name> ...
#   FR-084: a8k10 (8 deg, 10 kn), a6k25 (6 deg, 25 kn)        FR-082: warm25 (3 deg, 25 kn, 25 C)
#   FR-086: g100 g115 g13225 (3 deg, 7 m/s, --refine 1, 1.15, 1.3225, FR-074's tight bands; strip loads written to <name>.strip.txt)
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out-dir}"; shift
[ $# -gt 0 ] || { echo "name at least one case" >&2; exit 2; }
mkdir -p "$out"; out="$(cd "$out" && pwd)"
lease="${CFDW_LEASE_DIR:-}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
study=(--cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000)   # FR-074's caps 3e-6/6e-7 at the stop tolerance before FR-075 (README)

dotnet build src/CfdWorkbench.Cli -c Release -v q -nologo
rm -rf "$out/cli"   # a copy, so a later build cannot touch the running solve
cp -r src/CfdWorkbench.Cli/bin/Release/net10.0 "$out/cli"

release() { [ -z "$lease" ] || rm -f "$lease/SOLVER-BUSY"; }
trap release EXIT

for name in "$@"; do
  temp=15; extra=()
  case "$name" in
    a8k10) alpha=8; speed=5.14444 ;;
    a6k25) alpha=6; speed=12.861111 ;;
    warm25) alpha=3; speed=12.861111; temp=25 ;;
    g100) alpha=3; speed=7.0; extra=(--refine 1 "${study[@]}") ;;
    g115) alpha=3; speed=7.0; extra=(--refine 1.15 "${study[@]}") ;;
    g13225) alpha=3; speed=7.0; extra=(--refine 1.3225 "${study[@]}") ;;
    *) echo "unknown case '$name'" >&2; exit 2 ;;
  esac
  dir="$out/$name"
  if [ -s "$dir/run.json" ] && grep -q '"runId"' "$dir/run.json"; then
    echo "$name: has a result, not solved again"
  else
    [ ! -e "$dir" ] || mv "$dir" "$dir.dead-$(date +%Y%m%d-%H%M%S)"
    if [ -n "$lease" ]; then
      while [ -e "$lease/JOIN-HOLD" ]; do echo "$name: JOIN-HOLD present, waiting $(date -Is)"; sleep 600; done
      echo "$name $(date -Is)" > "$lease/SOLVER-BUSY"
    fi
    mkdir -p "$dir/runs"
    echo "$name: start $(date -Is), alpha $alpha, speed $speed m/s, $temp C ${extra[*]}"
    status=0
    if [ "$temp" = 15 ]; then
      "$out/cli/CfdWorkbench.Cli.exe" cfd-run run example --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" \
        --distro "$distro" --mesher structured --speed "$speed" --alpha "$alpha" "${extra[@]}" --json > "$dir/run.json" || status=$?
    else
      dotnet run -c Release docs/proof/fr082-warm-water/warm-run.cs -- "$(cygpath -w "$dir/runs")" "$distro" "$speed" "$alpha" "$temp" \
        > "$dir/run.json" || status=$?
    fi
    echo "$name: end $(date -Is), exit $status"
    if [ "$status" = 0 ] && [ "${name:0:1}" = g ]; then
      bash docs/proof/fr057-structured-wing/strip-loads.sh "$dir" > "$dir.strip.txt" || echo "$name: strip loads failed"
    fi
    release
  fi
  py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "$name: no y+ sample"
done
