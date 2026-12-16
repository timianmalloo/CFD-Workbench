#!/usr/bin/env bash
# Live start for FR-117: a runs folder chosen in the Run area is the root the product factory stages in.
# One Desktop check (RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere): the Run area's runs-folder panel chooses
# "<scratch>/chosen runs"; the product factory (the real Solver setup facts, the qualified distro) reads that choice; the root 2D-section
# case starts from the Run button, stages under the chosen folder and iterates; at the fifth iteration the check presses Cancel.
# The choice's app folder is a scratch folder under .tmp-cfd/, so the real remembered folder is never changed.
# Pass rule, written before the run (README): one run folder under the chosen folder, simpleFoam's log there with at least five
# iterations, and no default folder made beside the choice.
# Needs: Windows, the qualified WSL 2 distro, and the solver lease in a window the coordinator grants (never beside a solve); inside the
# coordinator's JOIN-HOLD window run it with CFDW_COORDINATOR_WINDOW=1.
# Output stays under .tmp-cfd/ (git-ignored; logs carry the host and user names). Usage: bash docs/proof/runs-folder-choice/run-live.sh
set -euo pipefail
cd "$(dirname "$0")/../../.."
mkdir -p .tmp-cfd

lease_dir=${CFDW_LEASE_DIR:-D:/Projects/CFD-Workbench/.tmp-cfd}
busy="$lease_dir/SOLVER-BUSY"
hold="$lease_dir/JOIN-HOLD"
# SOLVER-BUSY always refuses. JOIN-HOLD refuses unless the coordinator opened this window under its own hold (CFDW_COORDINATOR_WINDOW=1).
if [ -e "$busy" ]; then
  echo "the machine is leased: $(cat "$busy" 2>/dev/null)" >&2
  exit 2
fi
if [ -e "$hold" ] && [ "${CFDW_COORDINATOR_WINDOW:-}" != "1" ]; then
  echo "the machine is held for a join: $(cat "$hold" 2>/dev/null)" >&2
  exit 2
fi
owner="w2r2-setup-folder $(date -u +%FT%TZ) runs folder chosen in the app (2D section, cancelled at iteration 5)"
echo "$owner" > "$busy"
# Release only our own line: a lease another owner wrote since is left alone.
trap 'if [ "$(cat "$busy" 2>/dev/null)" = "$owner" ]; then rm -f "$busy"; fi' EXIT

dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q -nologo
base=".tmp-cfd/runs-folder proof $(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "$base"
log="$base/desktop.log"
status=0
set +e
CFDW_LIVE_WSL_RUNSFOLDER=1 CFDW_LIVE_RUNS_ROOT="$(cd "$base" && (pwd -W 2>/dev/null || pwd))" \
  CFD_TEST_ONLY=RunsFolder_LiveWsl_ChosenInTheRunArea_SectionStagesAndIteratesThere \
  tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --wave10-ui > "$log" 2>&1
status=$?
set -e
grep -E "^(PASS|FAIL|SKIP) RunsFolder_Live|^LIVE-RUNSFOLDER" "$log" || true
echo "== harness exit $status (log: $log)"
exit $status
