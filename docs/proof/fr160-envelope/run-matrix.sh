#!/usr/bin/env bash
# FR-160 Wave-2 warm-water envelope validation matrix (Rulings 351, 358, 361, 362), one solve at a time, through the
# product pipeline: `cfd-run run --beyond-checked-limit --mesher structured`, 25 kn (12.861111 m/s), 2000 iterations and
# default bands. About 2.5-3.5 h each on 16 MPI ranks; run nothing heavy beside (FR-073).
#
# Ruling 361 fail-fast order:
#   t245_a10  tapered.foil, 25 kn, fresh, 24.5 C, +10 deg  (Probe #1 — run first!)
#   e245_a10  example.foil, 25 kn, fresh, 24.5 C, +10 deg
#   t245_am4  tapered.foil, 25 kn, fresh, 24.5 C,  -4 deg
#   e245_am4  example.foil, 25 kn, fresh, 24.5 C,  -4 deg
#   t245_a6   tapered.foil, 25 kn, fresh, 24.5 C,  +6 deg
#   e245_a6   example.foil, 25 kn, fresh, 24.5 C,  +6 deg
#   t245_a3   tapered.foil, 25 kn, fresh, 24.5 C,  +3 deg
#   e245_a3   example.foil, 25 kn, fresh, 24.5 C,  +3 deg
#   e18s_a10  example.foil, 25 kn, salt,  18   C, +10 deg
#   a10k25    example.foil, 25 kn, salt,  15   C, +10 deg  (Ruling 351 check)
#
# A case whose run.json already holds a runId is not solved again (its y+ is read again). A case with an empty or partial
# run.json is moved aside to <name>.dead-<time> and run again (infrastructure failure only; both records stay).
#
# Machine lease: with CFDW_LEASE_DIR set, waits every 30 s while JOIN-HOLD or SOLVER-BUSY exists (Ruling 362), claims
# SOLVER-BUSY with noclobber for exactly as long as one solve runs, and deletes it only if the line is still its own.
#
# Raw outputs stay outside git (e.g., .tmp-cfd/fr160-runs) and are never committed: they carry machine metadata.
# Usage (Git bash): bash docs/proof/fr160-envelope/run-matrix.sh <out-dir> <name> ...
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out-dir}"; shift
[ $# -gt 0 ] || { echo "name at least one case" >&2; exit 2; }
mkdir -p "$out"; out="$(cd "$out" && pwd)"
export MSYS_NO_PATHCONV=1
lease="${CFDW_LEASE_DIR:-}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
owner="${CFDW_LEASE_OWNER:-t5-cfd-validation}"
mine=""

wait_free() {
  [ -n "$lease" ] || return 0
  while [ -e "$lease/JOIN-HOLD" ] || [ -e "$lease/SOLVER-BUSY" ]; do
    echo "$1: machine not free ($(cat "$lease/JOIN-HOLD" "$lease/SOLVER-BUSY" 2>/dev/null | tr '\n' ' ')), waiting 30 s $(date -Is)"
    sleep 30
  done
}

claim() {
  [ -n "$lease" ] || return 0
  while true; do
    wait_free "$1"
    local line="$owner $1 $(date -Is)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then
      mine="$line"
      if [ -e "$lease/JOIN-HOLD" ]; then release; continue; fi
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

# A copy of the built command line, so a later build cannot touch a running solve. Build it Release before the window.
[ -x src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe ] || { echo "build src/CfdWorkbench.Cli Release first" >&2; exit 2; }
rm -rf "$out/cli"
cp -r src/CfdWorkbench.Cli/bin/Release/net10.0 "$out/cli"
tapered="$(cygpath -w "$PWD/docs/proof/fr077-speed-range/tapered.foil")"

for name in "$@"; do
  case "$name" in
    t245_a10) foil="$tapered"; water=fresh; temp=24.5; alpha=10 ;;
    e245_a10) foil=example;    water=fresh; temp=24.5; alpha=10 ;;
    t245_am4) foil="$tapered"; water=fresh; temp=24.5; alpha=-4 ;;
    e245_am4) foil=example;    water=fresh; temp=24.5; alpha=-4 ;;
    t245_a6)  foil="$tapered"; water=fresh; temp=24.5; alpha=6  ;;
    e245_a6)  foil=example;    water=fresh; temp=24.5; alpha=6  ;;
    t245_a3)  foil="$tapered"; water=fresh; temp=24.5; alpha=3  ;;
    e245_a3)  foil=example;    water=fresh; temp=24.5; alpha=3  ;;
    e18s_a10) foil=example;    water=salt;  temp=18;   alpha=10 ;;
    a10k25)   foil=example;    water=salt;  temp=15;   alpha=10 ;;
    *) echo "unknown case '$name'" >&2; exit 2 ;;
  esac
  dir="$out/$name"
  if [ -s "$dir/run.json" ] && grep -q '"runId"' "$dir/run.json"; then
    echo "$name: has a result, not solved again"
  else
    [ ! -e "$dir" ] || mv "$dir" "$dir.dead-$(date +%Y%m%d-%H%M%S)"
    claim "$name"
    mkdir -p "$dir/runs"
    echo "$name: start $(date -Is), alpha $alpha, 25 kn, $water water at $temp C"
    status=0
    "$out/cli/CfdWorkbench.Cli.exe" cfd-run run "$foil" --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" \
      --distro "$distro" --mesher structured --speed 12.861111 --alpha "$alpha" --water "$water" --water-temp "$temp" --beyond-checked-limit \
      --json > "$dir/run.json" || status=$?
    echo "$name: end $(date -Is), exit $status"
    release
  fi
  py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "$name: no y+ sample"
done
