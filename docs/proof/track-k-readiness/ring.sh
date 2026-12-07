#!/usr/bin/env bash
# Track K: one Desktop readiness run of a tree, logged and counted.
# Usage: ring.sh <tree> <label> [CFD_TEST_ONLY prefixes]
# The tree must already be built in Release. The log goes to .tmp-tests/track-k/<label>.log in this checkout
# (git-ignored), and one count line is appended to .tmp-tests/track-k/summary.txt.
set -uo pipefail
tree=$1
label=$2
only=${3:-}
here=$(cd "$(dirname "$0")/../../.." && pwd)
out="$here/.tmp-tests/track-k"
mkdir -p "$out"
log="$out/$label.log"
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
commit=$(git -C "$tree" rev-parse --short HEAD)
start=$(date +%s)
cd "$tree" || exit 2
if [ -n "$only" ]; then
  CFD_TEST_ONLY="$only" "$exe" --harness --readiness > "$log" 2>&1
else
  "$exe" --harness --readiness > "$log" 2>&1
fi
code=$?
end=$(date +%s)
count() { grep -c "$1" "$log"; }
printf '%s commit=%s exit=%s secs=%s PASS=%s FAIL=%s SKIP=%s READINESS-MISS=%s log=%s\n' \
  "$label" "$commit" "$code" "$((end - start))" "$(count '^PASS ')" "$(count '^FAIL ')" "$(count '^SKIP')" \
  "$(count '^READINESS-MISS ')" "$log" >> "$out/summary.txt"
tail -n 1 "$out/summary.txt"
