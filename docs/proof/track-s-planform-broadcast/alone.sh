#!/usr/bin/env bash
# alone.sh <tag> <runs> <check names comma-separated, or "" for all> [flag]
# Runs the Release Desktop harness alone, once per run, and keeps the result lines.
#   SectionReleaseFreeze alone:  alone.sh freeze 3 Readiness_SectionReleaseFreeze_Under50Ms --readiness
#   Perf ceilings (held, free):  alone.sh perf 3 "" --perf-ceilings
set -u
tag="$1"; runs="$2"; only="$3"; flag="${4:---readiness}"
root="$(cd "$(dirname "$0")/../../.." && pwd -P)"
out="${S_OUT:-${TMPDIR:-/tmp}/track-s}"; mkdir -p "$out"
exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
cd "$root" || exit 2
for i in $(seq 1 "$runs"); do
  log="$out/$tag-$i.log"
  if [ -n "$only" ]; then CFD_TEST_ONLY="$only" "$exe" --harness "$flag" > "$log" 2>&1
  else "$exe" --harness "$flag" > "$log" 2>&1; fi
  echo "== $tag run $i exit $?"
  grep -E '^(PASS|FAIL|SKIP)|READINESS|MEASURE|p95|LOAD' "$log" | cut -c1-400
done
