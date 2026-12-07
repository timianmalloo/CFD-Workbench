#!/usr/bin/env bash
# Track K2 bisect step for one check: good when it passes, bad when it fails with <bad pattern>, 125 (skip) otherwise.
# Usage (from the bisect worktree): bisect-check.sh <check name> <bad pattern> <tag>
set -uo pipefail
out=${K2_OUT:?set K2_OUT to a log folder outside .tmp-tests (the gate clears .tmp-tests)}
name=$1; bad=$2; tag=$3
tree=$(pwd)
sha=$(git rev-parse --short HEAD)
log="$out/bisect-$tag-$sha.log"
if ! dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q -nologo > "$log.build" 2>&1; then
  echo "$sha build-failed" >> "$out/bisect-$tag.txt"; exit 125
fi
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
for args in "--harness --readiness" "--harness --plan-canvas" "--harness" "--readiness" "--plan-canvas" ""; do
  CFD_TEST_ONLY=$name timeout 300 "$exe" $args > "$log" 2>&1
  grep -qE "^(PASS|FAIL) $name" "$log" && break
done
if grep -q "^PASS $name" "$log"; then echo "$sha pass" >> "$out/bisect-$tag.txt"; exit 0; fi
if grep -q "^FAIL $name.*$bad" "$log"; then echo "$sha bad" >> "$out/bisect-$tag.txt"; exit 1; fi
echo "$sha other: $(grep -m1 "$name" "$log" | cut -c1-200)" >> "$out/bisect-$tag.txt"; exit 125
