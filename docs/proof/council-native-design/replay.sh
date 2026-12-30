#!/usr/bin/env bash
# Git Bash, from any location. The harnesses use fake HTTP. No credentials or live solver switches.
set -euo pipefail
cd "$(dirname "$0")/../../.."
primary="$(git worktree list --porcelain | sed -n '1s/^worktree //p')"
locks="$primary/.tmp-cfd"
check_hold() {
  if [[ -e "$locks/JOIN-HOLD" ]]; then echo "The primary join has the machine." >&2; exit 2; fi
}
check_hold
for name in Analysis Cli Desktop; do
  check_hold
  dotnet build "tests/CfdWorkbench.$name.Tests" -c Release --nologo -v:q
done
check_hold
CFD_TEST_ONLY='CouncilNative_,CouncilSource_,MultiModelRigorCouncil_' \
  tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness
check_hold
CFD_TEST_ONLY='WingCouncilCli_' \
  tests/CfdWorkbench.Cli.Tests/bin/Release/net10.0/CfdWorkbench.Cli.Tests.exe --harness
mkdir -p "$locks"
check_hold
lock="$locks/DESKTOP-BUSY"
token="council-proof-$$ $(date -u +%FT%TZ)"
( set -o noclobber; echo "$token" > "$lock" )
release_lock() {
  if [[ -f "$lock" && "$(cat "$lock")" == "$token" ]]; then rm -- "$lock"; fi
}
trap release_lock EXIT
check_hold
CFD_TEST_ONLY='StudioDesktop_WingCouncil_' \
  tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --studio-desktop
