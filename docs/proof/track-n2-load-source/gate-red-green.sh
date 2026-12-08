#!/usr/bin/env bash
# Track N2, Ruling 298: the planted spinning frame (ReadinessGate_SpinningFrame_LoadWithoutOwnCpu) at a quiet load and
# under a planted load of 8 busy `yes` processes. Prints each run's MEASURE line: outcome=FAIL quiet, READINESS-MISS
# loaded. Run from the repo root after a Release build:
#
#   bash docs/proof/track-n2-load-source/gate-red-green.sh <out-dir>
set -uo pipefail
out="${1:?usage: gate-red-green.sh <out-dir>}"; mkdir -p "$out"
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
[ -f "$exe" ] || exe="${exe%.exe}"
spin() { CFD_TEST_ONLY=ReadinessGate_ "$exe" --harness --shell-model > "$out/$1.log" 2>&1; echo "$1: exit $?"; grep -e '^MEASURE' -e '^PASS ' -e '^FAIL ' "$out/$1.log"; }
spin quiet
pids=()
for _ in 1 2 3 4 5 6 7 8; do yes > /dev/null & pids+=($!); done
spin loaded
kill "${pids[@]}"
