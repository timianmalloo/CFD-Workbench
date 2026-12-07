#!/usr/bin/env bash
# Track K2: one Desktop harness run of the branch tree, logged into the scratch folder (outside git, outside .tmp-tests).
# Usage: run.sh <label> <suite flag, e.g. --readiness> [CFD_TEST_ONLY prefixes]
set -uo pipefail
tree=${K2_TREE:?set K2_TREE to the checkout under test}
out=${K2_OUT:?set K2_OUT to a log folder outside .tmp-tests (the gate clears .tmp-tests)}
label=$1
flag=$2
only=${3:-}
log="$out/$label.log"
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
commit=$(git -C "$tree" rev-parse --short HEAD)
start=$(date +%s)
cd "$tree" || exit 2
if [ -n "$only" ]; then
  CFD_TEST_ONLY="$only" "$exe" --harness $flag > "$log" 2>&1
else
  "$exe" --harness $flag > "$log" 2>&1
fi
code=$?
end=$(date +%s)
count() { grep -c "$1" "$log"; }
printf '%s commit=%s exit=%s secs=%s PASS=%s FAIL=%s SKIP=%s READINESS-MISS=%s log=%s\n' \
  "$label" "$commit" "$code" "$((end - start))" "$(count '^PASS ')" "$(count '^FAIL ')" "$(count '^SKIP')" \
  "$(count '^READINESS-MISS ')" "$log" >> "$out/summary.txt"
tail -n 1 "$out/summary.txt"
grep -E '^(FAIL|READINESS-MISS) ' "$log" | cut -c1-400
