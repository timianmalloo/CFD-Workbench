#!/usr/bin/env bash
# The T5 validation runs of the 3D wing (FR-084 angles, FR-086 grid study), one at a time, through the product pipeline:
# `cfd-run run --mesher structured`, salt water at 15 C. FR-082 (25 C) has its own script, docs/proof/fr082-warm-water/run-warm-cli.sh. 2 to 12 h each on 16 ranks; run nothing heavy beside.
#
# A case whose run.json already holds a run id is skipped (its y+ is read again), so a dead session loses no finished solve. A case
# with an empty or partial run.json is moved aside to <name>.dead-<time> and run again.
#
# Machine lease (optional): with CFDW_LEASE_DIR set, before the build and before each solve the script waits while
# $CFDW_LEASE_DIR/JOIN-HOLD or $CFDW_LEASE_DIR/SOLVER-BUSY exists (checked every 10 min). It then claims SOLVER-BUSY with noclobber
# (the claim fails, and the wait resumes, if another track wrote it first), holds it with its owner line, case name and start time
# for exactly as long as the solve runs, and deletes it only if the line is still its own.
#
# The cases stay under the output folder (git-ignored .tmp-cfd by default) and are never committed: they carry the host name.
# Usage (Git bash, repo root or anywhere): bash docs/proof/fr084-angles/run-cases.sh <out-dir> <name> ...
#   FR-084: a8k10 (8 deg, 10 kn), a6k25 (6 deg, 25 kn)
#   FR-086: g100 g115 g13225 (3 deg, 7 m/s, --refine 1, 1.15, 1.3225, FR-074's tight bands; strip loads written to <name>.strip.txt)
# CFDW_CLI_ROOT=<checkout>: run the cases with that checkout's Release command line, built there beforehand (it is copied, not built).
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out-dir}"; shift
[ $# -gt 0 ] || { echo "name at least one case" >&2; exit 2; }
mkdir -p "$out"; out="$(cd "$out" && pwd)"
lease="${CFDW_LEASE_DIR:-}"
distro=(); [ -z "${CFDW_DISTRO:-}" ] || distro=(--distro "$CFDW_DISTRO")   # default: the command line picks its own distro
study=(--cl-band 6e-5 --cd-band 1.2e-5 --max-iterations 4000)   # FR-074's caps 3e-6/6e-7 at the stop tolerance before FR-075 (README)

owner="${CFDW_LEASE_OWNER:-t5-cfd-validation}"
mine=""   # the SOLVER-BUSY line this script wrote, while it holds the lease

wait_free() {
  [ -n "$lease" ] || return 0
  while [ -e "$lease/JOIN-HOLD" ] || [ -e "$lease/SOLVER-BUSY" ]; do
    echo "$1: machine not free ($(cat "$lease/JOIN-HOLD" "$lease/SOLVER-BUSY" 2>/dev/null | tr '\n' ' ')), waiting $(date -Is)"
    sleep 600
  done
}

claim() {
  [ -n "$lease" ] || return 0
  while true; do
    wait_free "$1"
    local line="$owner $1 $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then
      mine="$line"
      if [ -e "$lease/JOIN-HOLD" ]; then release; continue; fi   # a join asked for the machine as the claim was made
      return 0
    fi
  done
}

release() {
  [ -n "$lease" ] && [ -n "$mine" ] || return 0
  [ "$(head -n 1 "$lease/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$lease/SOLVER-BUSY"
  mine=""
}
trap release EXIT

wait_free build
cli_root="${CFDW_CLI_ROOT:-$PWD}"   # the checkout whose Release command line runs the cases (default: this one, built here)
[ -n "${CFDW_CLI_ROOT:-}" ] || dotnet build src/CfdWorkbench.Cli -c Release -v q -nologo
[ -x "$cli_root/src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe" ] || { echo "no Release CLI under $cli_root" >&2; exit 2; }
echo "cli: $cli_root at $(git -C "$cli_root" rev-parse --short HEAD)"
rm -rf "$out/cli"   # a copy, so a later build cannot touch the running solve
cp -r "$cli_root/src/CfdWorkbench.Cli/bin/Release/net10.0" "$out/cli"

for name in "$@"; do
  extra=()
  case "$name" in
    a8k10) alpha=8; speed=5.14444 ;;
    a6k25) alpha=6; speed=12.861111 ;;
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
    claim "$name"
    mkdir -p "$dir/runs"
    echo "$name: start $(date -Is), alpha $alpha, speed $speed m/s, 15 C ${extra[*]}"
    status=0
    "$out/cli/CfdWorkbench.Cli.exe" cfd-run run example --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" \
      "${distro[@]}" --mesher structured --speed "$speed" --alpha "$alpha" "${extra[@]}" --json > "$dir/run.json" || status=$?
    echo "$name: end $(date -Is), exit $status"
    if [ "$status" = 0 ] && [ "${name:0:1}" = g ]; then
      bash docs/proof/fr057-structured-wing/strip-loads.sh "$dir" > "$dir.strip.txt" || echo "$name: strip loads failed"
    fi
    release
  fi
  py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "$name: no y+ sample"
done
