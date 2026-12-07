#!/usr/bin/env bash
# Track K: one run of the 22 named checks (every Check("Properties_MultiplePoints_...") and Check("GroupDrag_...") on
# main 17d7e31e): 13 in the readiness ring, 8 in --controller-shell, 1 in --shell-window. Three command lines, the same
# on every tree. Usage: cluster.sh <tree> <label>. Logs: .tmp-tests/track-k/<label>-{readiness,controller,shell}.log;
# one count line per run in .tmp-tests/track-k/cluster.txt.
set -uo pipefail
tree=$1
label=$2
here=$(cd "$(dirname "$0")/../../.." && pwd)
out="$here/.tmp-tests/track-k"
mkdir -p "$out"
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
commit=$(git -C "$tree" rev-parse --short HEAD)
cd "$tree" || exit 2
# GroupDrag_Captures_AgainstTheMockup registers only with GRP_CAPTURE_DIR set, so the run sets it on every tree.
mkdir -p "$out/captures"
GRP_CAPTURE_DIR="$out/captures" CFD_TEST_ONLY="Properties_MultiplePoints_,GroupDrag_" "$exe" --harness --readiness > "$out/$label-readiness.log" 2>&1
CFD_TEST_ONLY="GroupDrag_" "$exe" --harness --controller-shell > "$out/$label-controller.log" 2>&1
CFD_TEST_ONLY="Properties_MultiplePoints_MixedReadOnly" "$exe" --harness --shell-window > "$out/$label-shell.log" 2>&1
logs=("$out/$label-readiness.log" "$out/$label-controller.log" "$out/$label-shell.log")
pass=$(cat "${logs[@]}" | grep -cE '^PASS (Properties_MultiplePoints_|GroupDrag_)')
fail=$(cat "${logs[@]}" | grep -cE '^FAIL ')
skip=$(cat "${logs[@]}" | grep -cE '^SKIP')
printf '%s commit=%s PASS22=%s FAIL=%s SKIP=%s\n' "$label" "$commit" "$pass" "$fail" "$skip" >> "$out/cluster.txt"
tail -n 1 "$out/cluster.txt"
