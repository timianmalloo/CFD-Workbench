#!/usr/bin/env bash
# run.sh <out.tsv> [names or groups, with commas] [first cells in um, with commas]: the wing family, meshed and measured in memory. No WSL, no solver.
# A step takes at most about five minutes and one slot. Rows that are in the file are kept, so a stopped run goes on where it was.
# HEAVY may hold the command that takes a slot. Exit: 0 all rows are there, 1 a step or the build failed.
set -u
out=$(realpath -m "${1:?out file}"); names=${2:-}; cells=${3:-1.40,1.15}
cd "$(dirname "$0")/../../.." || exit 2
command -v cygpath > /dev/null && out=$(cygpath -m "$out")
project=docs/proof/wing-family/runner
# A worker that another session left behind can lack the right to write here, so this build shares none.
${HEAVY:-} dotnet build "$project" -c Release -nologo -v q -nodeReuse:false > "$out.log" 2>&1 || { tail -n 20 "$out.log"; exit 1; }
while :; do
  rm -f "$out.left"
  ${HEAVY:-} dotnet "$project/bin/Release/net10.0/CfdWorkbench.Core.Tests.dll" "$out" "$names" "$cells" > "$out.log" 2>&1 || { tail -n 20 "$out.log"; exit 1; }
  [ -e "$out.left" ] || { echo "the step did not say how many are left"; exit 1; }
  left=$(cat "$out.left"); echo "$(date -u +%T) $(($(wc -l < "$out") - 1)) rows, $left left"
  [ "$left" = 0 ] && break
done
rm -f "$out.left" "$out.log"
