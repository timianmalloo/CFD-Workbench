#!/usr/bin/env bash
# run.sh <out.tsv> [names or groups, with commas]: the wing family, meshed and measured in memory. No WSL, no solver.
# One step takes at most about five minutes and one slot; the rows already in the file are kept, so a stopped run goes on where it was.
# HEAVY may hold the command that takes a slot. Needs the Release build of the Core tests. Exit: 0 all rows are there, 1 a step failed.
set -u
out=$(realpath -m "${1:?out file}"); names=${2:-}
cd "$(dirname "$0")/../../.." || exit 2
command -v cygpath > /dev/null && out=$(cygpath -m "$out")
exe=tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests; [ -e "$exe.exe" ] && exe="$exe.exe"
export CFD_WING_FAMILY_OUT="$out" CFD_WING_FAMILY="$names"
while :; do
  rm -f "$out.left"
  ${HEAVY:-} "$exe" -explicit only -method CfdWorkbench.Core.Tests.WingFamilyTests.Family_OnDemand > "$out.log" 2>&1 || { tail -n 20 "$out.log"; exit 1; }
  [ -e "$out.left" ] || { echo "the step wrote no count of what is left"; exit 1; }
  left=$(cat "$out.left"); echo "$(date -u +%T) $(($(wc -l < "$out") - 1)) rows, $left left"
  [ "$left" = 0 ] && break
done
rm -f "$out.left" "$out.log"
