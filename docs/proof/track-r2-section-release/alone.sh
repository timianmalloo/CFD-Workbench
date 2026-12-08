#!/usr/bin/env bash
# alone.sh <tag> <runs> <check names comma-separated> [extra flag]
# Runs the Release Desktop harness alone, once per run, and keeps the result lines.
set -u
tag="$1"; runs="$2"; only="$3"; flag="${4:---readiness}"
root="$(cd "$(dirname "$0")/../../.." && pwd -P)"
out="${R2_OUT:-${TMPDIR:-/tmp}/track-r2}"; mkdir -p "$out"
exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
cd "$root" || exit 2
for i in $(seq 1 "$runs"); do
  log="$out/$tag-$i.log"
  CFD_TEST_ONLY="$only" "$exe" --harness "$flag" > "$log" 2>&1
  echo "== $tag run $i exit $?"
  grep -E '^(PASS|FAIL|SKIP)|READINESS|MEASURE|PROBE' "$log" | cut -c1-400
done
