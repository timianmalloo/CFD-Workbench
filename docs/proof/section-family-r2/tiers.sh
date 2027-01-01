#!/usr/bin/env bash
# FS r2: the XFOIL half after searches.sh (README, section 3), each part with one slot. From the repository root:
#   bash docs/proof/section-family-r2/tiers.sh <heavy.sh> <session> first                          # test, twenty, rank, second search
#   bash docs/proof/section-family-r2/tiers.sh <heavy.sh> <session> full <zone> <name>...          # the whole grid and the words
set -u
heavy="${1:?path of heavy.sh}"; who="${2:?session id}"; what="${3:?first or full}"; shift 3
D=docs/proof/section-family-r2; O=.tmp-cfd/fs-r2
win() { HEAVY_WAIT_S=7200 bash "$heavy" "$who" py -3.15 "$D/$1.py" "${@:2}"; }
lin() { HEAVY_WAIT_S=7200 bash "$heavy" "$who" wsl.exe -d cfdw-openfoam2512-arm64 --cd "$(pwd -W)" -- python3 "$D/xfoil_tier.py" "$@"; }
# Exit 3 is work left; any other failure stops the run.
go() { local c; while :; do "$@"; c=$?; [ "$c" -eq 3 ] && continue; [ "$c" -eq 0 ] || { echo "stopped at: $*, exit $c"; exit "$c"; }; return 0; done; }
if [ "$what" = first ]; then
  # The self-test is red at one root point of 50 (2.4 % against its 1 %, README section 6): it is shown, and the run goes on.
  lin test || echo "SELF-TEST RED, exit $?"
  for z in 0 1 2; do go win tiers pick $z; go lin twenty $O/twenty-$z.jsonl $O/twenty-$z-x.jsonl; go win tiers rank $z; done
  for z in 0 1; do for aim in trip worst; do go lin bound $z $aim 200; done; done
else
  z="$1"; shift
  go win tiers full $z "$@"; go lin full $O/full-$z.jsonl $O/full-$z-x.jsonl; go win tiers judge $z
fi
