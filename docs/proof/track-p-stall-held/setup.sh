#!/usr/bin/env bash
# Track P: detached worktrees for the held-rise A/B, each built Release, plus the Core harness used as co-load.
# usage: setup.sh <logdir> <name=commit>...   (worktrees land at /d/Projects/CFD-P-<name>)
set -uo pipefail
logs=$1; shift
repo=/d/Projects/CFD-Workbench-perf-frame-stall-held-rise
for spec in "$@"; do
  name=${spec%%=*}; commit=${spec#*=}; tree=/d/Projects/CFD-P-$name
  [ -d "$tree" ] || git -C "$repo" worktree add --detach "$tree" "$commit" > "$logs/wt-$name.log" 2>&1 || { echo "WORKTREE FAILED $name"; exit 2; }
  dotnet build "$tree/tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj" -c Release -nologo -v q > "$logs/build-$name.log" 2>&1 \
    && echo "BUILT $name $(git -C "$tree" rev-parse --short HEAD)" || { echo "BUILD FAILED $name"; exit 3; }
done
dotnet build "$repo/tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj" -c Release -nologo -v q > "$logs/build-core.log" 2>&1 \
  && echo "BUILT core" || { echo "BUILD FAILED core"; exit 3; }
echo "SETUP-DONE"
