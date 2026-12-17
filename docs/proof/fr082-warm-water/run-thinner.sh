#!/usr/bin/env bash
# FR-082's runs on the thinner first cell (docs/proof/fr082-warm-water/design-thinner-cell.md, section 4), one at a time, through the
# product pipeline: `cfd-run run --beyond-checked-limit --mesher structured`, 25 knots, 2000 iterations and the default bands. Each run
# is above Ruling 342's limit, so it needs the override, and its record says so. About 2.5 h each on 16 ranks; run nothing heavy beside.
#
#   Target (25 C fresh, 1.44076e7 per metre): r1 example 3 deg, r2 tapered 3 deg, r3 example 6 deg, r4 tapered 6 deg
#   Fallback (25 C salt, 1.37239e7 per metre): f1 f2 f3 f4, the same wings and angles
#
# A case whose run.json already holds a run id is not solved again (its y+ is read again). A case with an empty or partial run.json
# is moved aside to <name>.dead-<time> and run again: an infrastructure failure only, and both records stay (design section 6).
#
# Machine lease, as docs/proof/fr084-angles/run-cases.sh: with CFDW_LEASE_DIR set the script waits while JOIN-HOLD or SOLVER-BUSY
# exists, claims SOLVER-BUSY with noclobber for exactly as long as one solve runs, and deletes it only if the line is still its own.
# Start it only on the coordinator's go.
#
# The cases stay under the output folder (git-ignored .tmp-cfd by default) and are never committed: they carry the host name.
# Usage (Git bash): bash docs/proof/fr082-warm-water/run-thinner.sh <out-dir> <name> ...
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:?out-dir}"; shift
[ $# -gt 0 ] || { echo "name at least one case" >&2; exit 2; }
mkdir -p "$out"; out="$(cd "$out" && pwd)"
export MSYS_NO_PATHCONV=1
lease="${CFDW_LEASE_DIR:-}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
owner="${CFDW_LEASE_OWNER:-w2m1-fr082}"
mine=""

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
    r1) foil=example; alpha=3; water=fresh ;;
    r2) foil="$tapered"; alpha=3; water=fresh ;;
    r3) foil=example; alpha=6; water=fresh ;;
    r4) foil="$tapered"; alpha=6; water=fresh ;;
    f1) foil=example; alpha=3; water=salt ;;
    f2) foil="$tapered"; alpha=3; water=salt ;;
    f3) foil=example; alpha=6; water=salt ;;
    f4) foil="$tapered"; alpha=6; water=salt ;;
    *) echo "unknown case '$name'" >&2; exit 2 ;;
  esac
  dir="$out/$name"
  if [ -s "$dir/run.json" ] && grep -q '"runId"' "$dir/run.json"; then
    echo "$name: has a result, not solved again"
  else
    [ ! -e "$dir" ] || mv "$dir" "$dir.dead-$(date +%Y%m%d-%H%M%S)"
    claim "$name"
    mkdir -p "$dir/runs"
    echo "$name: start $(date -Is), alpha $alpha, 25 kn, $water water at 25 C"
    status=0
    "$out/cli/CfdWorkbench.Cli.exe" cfd-run run "$foil" --out "$(cygpath -w "$dir/case.cfdw.json")" --runs "$(cygpath -w "$dir/runs")" \
      --distro "$distro" --mesher structured --speed 12.861111 --alpha "$alpha" --water "$water" --water-temp 25 --beyond-checked-limit \
      --json > "$dir/run.json" || status=$?
    echo "$name: end $(date -Is), exit $status"
    release
  fi
  py -3.15 docs/proof/fr077-speed-range/y-plus.py "$(cygpath -w "$dir")" || echo "$name: no y+ sample"
done
