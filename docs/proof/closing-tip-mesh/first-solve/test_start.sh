#!/usr/bin/env bash
# Every refusal of start.sh, one at a time, against a scratch lock folder. Nothing is started: each call has --check.
# Usage (Git bash, repo root): bash docs/proof/closing-tip-mesh/first-solve/test_start.sh <prepared case folder>
set -u
case_dir="${1:?prepared case folder}"; here="$(cd "$(dirname "$0")" && pwd)"
locks="$(mktemp -d)"; trap 'rm -rf "$locks" "$copy"' EXIT
export CFDW_LEASE_DIR="$locks"
failed=0
ask() { # <what> <case folder> <words that must be said>
  local said; said="$(bash "$here/start.sh" "$2" --check 2>&1 | tail -1)"
  if [[ "$said" == *"$3"* ]]; then echo "PASS $1"; else echo "FAIL $1: $said"; failed=1; fi
}
# A copy that shares the big files by hard link and has its own small ones.
copy="$(dirname "$case_dir")/start-test"; rm -rf "$copy"; cp -rl "$case_dir" "$copy"
own() { cp "$copy/$1" "$copy/own.tmp" && rm "$copy/$1" && mv "$copy/own.tmp" "$copy/$1"; }

ask "nothing planted" "$case_dir" "READY"
echo x > "$locks/JOIN-HOLD"; ask "a join holds" "$case_dir" "a join holds the machine (JOIN-HOLD)"; rm "$locks/JOIN-HOLD"
echo x > "$locks/JOIN-PENDING"; ask "a join is pending" "$case_dir" "JOIN-PENDING"; rm "$locks/JOIN-PENDING"
echo "another solve" > "$locks/SOLVER-BUSY"; ask "another solve holds the lock" "$case_dir" "another solver step runs: another solve"; rm "$locks/SOLVER-BUSY"
own constant/polyMesh/boundary; echo "// changed" >> "$copy/constant/polyMesh/boundary"; ask "another mesh" "$copy" "not the checked one (boundary differs)"
rm "$copy/constant/polyMesh/boundary"; cp "$case_dir/constant/polyMesh/boundary" "$copy/constant/polyMesh/boundary"
own constant/triSurface/wing.stl; printf x >> "$copy/constant/triSurface/wing.stl"; ask "another reference" "$copy" "reference STL is not the drawn wing's"
mkdir "$copy/processor0"; ask "a used folder" "$copy" "was started before"; rmdir "$copy/processor0"
rm "$copy/mesh-record.json"; ask "no record" "$copy" "no mesh-record.json"
CFDW_DISTRO=no-such-distro ask "a Linux system that does not answer" "$case_dir" "REFUSED"
exit $failed
