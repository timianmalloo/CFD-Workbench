#!/usr/bin/env bash
# cube-loaded.sh <rounds> <width>: runs the cube-click check <width> processes at a time, <rounds> times (co-load).
set -u
rounds="$1"; width="$2"
root="$(cd "$(dirname "$0")/../../.." && pwd -P)"
out="${R1_OUT:-${TMPDIR:-/tmp}/track-r1}"; mkdir -p "$out"
exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
cd "$root" || exit 2
for r in $(seq 1 "$rounds"); do
  for w in $(seq 1 "$width"); do
    CFD_TEST_ONLY=View3d_CubeFaceClick_PresetOrthographicAndAnnounced "$exe" --harness --views > "$out/cubeload-$r-$w.log" 2>&1 &
  done
  wait
done
echo "pass $(grep -l '^PASS View3d_CubeFaceClick' "$out"/cubeload-*.log | wc -l) of $((rounds * width))"
grep -h '^FAIL View3d_CubeFaceClick' "$out"/cubeload-*.log | cut -c1-600
