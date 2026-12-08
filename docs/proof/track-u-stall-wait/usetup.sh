#!/usr/bin/env bash
# Track U: a detached scratch worktree at <commit> with P's probe and U's probe planted, built Release, plus this tree's
# Core harness (the G co-load). The scratch tree is never committed.
# usage: usetup.sh <logdir> <commit>   (the scratch tree lands at /d/Projects/CFD-U-probe)
set -uo pipefail
logs=$1; commit=$2
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../../.." && pwd)
tree=/d/Projects/CFD-U-probe
[ -d "$tree" ] || git -C "$repo" worktree add --detach "$tree" "$commit" > "$logs/wt.log" 2>&1 || { echo "WORKTREE FAILED"; exit 2; }
python "$repo/docs/proof/track-p-stall-held/probe.py" "$tree" || { echo "P PROBE FAILED"; exit 4; }
python "$here/uprobe.py" "$tree" || { echo "U PROBE FAILED"; exit 4; }
dotnet build "$tree/tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj" -c Release -nologo -v q > "$logs/build-probe.log" 2>&1 \
  || { echo "BUILD FAILED probe"; exit 3; }
echo "BUILT probe $(git -C "$tree" rev-parse --short HEAD)"
dotnet build "$repo/tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj" -c Release -nologo -v q > "$logs/build-core.log" 2>&1 \
  || { echo "BUILD FAILED core"; exit 3; }
echo "USETUP-DONE"
