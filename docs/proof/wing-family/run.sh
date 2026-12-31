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
# The rows that a step printed go into the file, also those of a step that was stopped.
keep() {
  [ -e "$out.log" ] || return 0
  [ -s "$out" ] || tr -d "\r" < "$out.log" | sed -n "s/^WING-HEAD\t//p" > "$out"
  tr -d "\r" < "$out.log" | sed -n "s/^WING-ROW\t//p" >> "$out"
  left=$(tr -d "\r" < "$out.log" | sed -n "s/^WING-LEFT\t//p"); mv "$out.log" "$out.last.log"
}
keep
while :; do
  ${HEAVY:-} "$exe" -explicit only -method CfdWorkbench.Core.Tests.WingFamilyTests.Family_OnDemand > "$out.log" 2>&1; rc=$?
  keep
  [ $rc = 0 ] && [ -n "$left" ] || { tail -n 20 "$out.last.log"; exit 1; }
  echo "$(date -u +%T) $(($(wc -l < "$out") - 1)) rows, $left left"
  [ "$left" = 0 ] && break
done
rm -f "$out.last.log"
