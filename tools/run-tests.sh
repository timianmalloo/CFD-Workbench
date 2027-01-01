#!/usr/bin/env bash
# run-tests.sh - build once, run every test project with dotnet test, report. Nothing else.
#
#   bash tools/run-tests.sh [Release|Debug] [--no-desktop] [--group=rest|--group=analysis-<k>/<n>]
#
# The four C# test projects are xunit v3 assemblies around console harnesses (tests/HarnessTests.cs): `dotnet test` runs each
# harness once and reports every PASS/FAIL/SKIP line as one test, plus the harness's exit code. After one build Core and
# Desktop run in parallel, then Analysis and Cli beside Core once Desktop ends; each writes its own log under .tmp-tests/.
# A project that passes without one succeeded test fails: an exit code is not a result. Python suites under tests/test_*.py
# run afterwards when any exist. Exit 0 when everything passed, 75 when the start is refused because a join holds the
# machine (Ruling 410 D1; the rows are in tools/join-ring.sh --self-test), 1 otherwise.
#
# --group (CI, one job for each): `analysis-k/n` runs part k of n of the Analysis harness alone; `rest` runs everything else but
# Desktop. The job `whole` of tests.yml proves that the groups were the whole run (tools/ci_whole_run.py). A run without it is whole.
#
# TMPDIR is set to a directory under the repository because the store tests refuse symlinked paths and a temp root can be one.
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd -P)"
cd "$root"
configuration=Release
no_desktop=0
group=
for arg in "$@"; do
  case "$arg" in
    Release|Debug) configuration=$arg ;;
    --no-desktop) no_desktop=1 ;;   # the Desktop harness samples pixels, focus and window geometry: it needs a real display
    --group=rest) group=rest; no_desktop=1 ;;
    --group=analysis-[1-9]/[1-9]) group=${arg#--group=analysis-}; no_desktop=1 ;;
    *) echo "usage: run-tests.sh [Release|Debug] [--no-desktop] [--group=rest|--group=analysis-<k>/<n>]"; exit 64 ;;
  esac
done
. "$root/tools/join-ring.sh"
# Before the first line that installs, deletes or builds. No child inherits the join's variable.
join_ring_may_start "$root" || exit 75
unset CFDW_JOIN_RUN
. "$root/tools/py-resolve.sh"   # py: the pinned Python (.python-version), installed when missing (Ruling 327 D3)
scratch="$root/.tmp-tests"
rm -rf "$scratch"
mkdir -p "$scratch/tmp"
export TMPDIR="$scratch/tmp" TMP="$scratch/tmp" TEMP="$scratch/tmp"   # .NET on Windows reads TMP/TEMP, not TMPDIR
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_TieredPGO=0
# Clear any inherited test-subset or probe selectors so a prior shell cannot narrow or redirect a harness.
unset CFD_TEST_ONLY 2>/dev/null || true
unset CFD_NATIVE_CAPABILITY_PROBE 2>/dev/null || true
unset CFD_DESKTOP_SLOTS_BASELINE 2>/dev/null || true
unset CFD_TEST_CHILD_WRAPPER 2>/dev/null || true
unset CFD_FORCE_HEAP_CORRUPTION 2>/dev/null || true
unset CFD_COMPARE_ENCODE_TIMING 2>/dev/null || true
unset CFD_SF2_TIMING 2>/dev/null || true
unset CFD_VERTICES_GC_PROBE
unset CFD_HARNESS_PART
unset CFD_HOSTED_RUN   # it leaves the timed Desktop checks out (tools/ci_desktop.py sets it for its own children)
for v in $(compgen -e | grep '^CFD_OWNER_STRIPPING_'); do unset "$v"; done
# The Desktop harness's own log (SUITE-TIME, MARGIN, INFO timing lines): dotnet test prints it only when a check fails.
export CFD_DESKTOP_HARNESS_LOG="$scratch/Desktop-harness.log"
# Every project's whole harness output, written when its run ends (<Project>-harness.log; Desktop's overwrites the tee above
# with the same lines plus stderr). dotnet test keeps only the last 40 lines of a red run.
export CFD_HARNESS_LOG_DIR="$scratch"

# The real run-folder root (%LOCALAPPDATA%\CFD Workbench\cfd-runs): tests inject a temporary root, so it must be the same
# after the suite. The guard only lists and compares; it never deletes (item 4, FR-080).
bash "$root/tools/runs-root-guard.sh" snapshot "$scratch/runs-root-before.txt"

started=$SECONDS
if ! dotnet build CFDWorkbench.slnx -c "$configuration" -nologo -v q; then
  echo "TESTS-RED build failed"
  exit 1
fi
echo "build $((SECONDS - started)) s ($configuration)"

projects=(Core Desktop Analysis Cli)
if [ "$no_desktop" -eq 1 ]; then projects=(Core Analysis Cli); echo "== CfdWorkbench.Desktop.Tests: not run (--no-desktop: needs a display)"; fi
case "$group" in
  "") ;;
  rest) projects=(Core Cli); echo "== CfdWorkbench.Analysis.Tests: not run (--group=rest)" ;;
  *) projects=(Analysis); export CFD_HARNESS_PART="$group"; echo "== only part $group of CfdWorkbench.Analysis.Tests" ;;
esac
# Desktop runs first beside Core alone, on half the processors; Analysis and Cli start when it ends. Core is the critical
# path (about 7.5 min against Desktop's 2-3), so the wall does not grow. 2026-12-03, 20-core laptop: a suite child uses
# about 1.7 cores, so the harness default (5/8, 12 slots) holds the machine at 97-99 % CPU alone. Beside all three
# projects it starved the dispatcher check Controller_PromoteSlice_PreviewOffUiThread_WindowStaysResponsive past 400 ms
# (419, 590, 1070 ms); beside Core's middle minutes the optimize check reached 23-31 s of its 30 s wait. An explicit
# CFD_DESKTOP_SLOTS still wins.
cpus=$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2)
export CFD_DESKTOP_SLOTS_BASELINE=$(( cpus > 1 ? cpus / 2 : 1 ))
pids=(); statuses=(); desktop=
reap() { local status=0; wait "${pids[$1]}" || status=$?; statuses[$1]=$status; }
for index in "${!projects[@]}"; do
  project="${projects[$index]}"
  if [ "$project" = Analysis ] && [ -n "$desktop" ]; then
    reap "$desktop"
    echo "Analysis and Cli start at $((SECONDS - started)) s, after Desktop ran on $CFD_DESKTOP_SLOTS_BASELINE slots"
  fi
  [ "$project" = Desktop ] && desktop=$index
  (
    # FR-060 (2026-12-09): uncapped, Core's harness took 13-19 of 20 cores (sampled every 10 s) beside Desktop's wall-clock
    # checks, and the held-drag p95 read 23-29 ms in the ring against 7.9 ms alone. Core gets the other half while Desktop
    # runs: .NET reads DOTNET_PROCESSOR_COUNT as Environment.ProcessorCount, which the Core code splits its work by.
    if [ "$project" = Core ] && [ "$no_desktop" -eq 0 ]; then export DOTNET_PROCESSOR_COUNT=$(( cpus - CFD_DESKTOP_SLOTS_BASELINE )); fi
    dotnet test "tests/CfdWorkbench.$project.Tests/CfdWorkbench.$project.Tests.csproj" -c "$configuration" --no-build \
      > "$scratch/$project.log" 2>&1
  ) &
  pids[$index]=$!
done

# The run summary dotnet test prints: "  total: N", "  failed: N", "  succeeded: N", "  skipped: N" on their own lines here, or
# on one "Test summary: total: N, failed: N, …" line; the key may follow a colour code, so the codes and CRs are dropped first.
# On CI the failed-test lines are colour-coded too, so the failure printout reads the plain text as well (2026-12-03: a
# CI failure printed no test name because "^failed " never matched "\033[31mfailed ").
plain() { tr -d '\r' < "$1" | sed "s/$(printf '\033')\[[0-9;]*[A-Za-z]//g"; }
count() { plain "$1" | sed -n "s/^\(.*[^A-Za-z]\)\{0,1\}$2: *\([0-9][0-9]*\).*/\2/p" | tail -1; }
failures_of() { plain "$1" | grep -E -A3 '^[[:space:]]*(failed|error) [A-Za-z]' || true; }
failed=0
for index in "${!projects[@]}"; do
  project="${projects[$index]}"
  [ -n "${statuses[$index]:-}" ] || reap "$index"
  status=${statuses[$index]}
  log="$scratch/$project.log"
  succeeded=$(count "$log" succeeded); skipped=$(count "$log" skipped); failures=$(count "$log" failed)
  echo "== CfdWorkbench.$project.Tests: ${succeeded:-0} passed, ${skipped:-0} skipped, ${failures:-0} failed, exit $status"
  if [ "$status" -ne 0 ]; then
    failures_of "$log"
    tail -30 "$log"
    echo "FAILED: CfdWorkbench.$project.Tests (exit $status)"
    failed=1
  elif [ "${succeeded:-0}" -eq 0 ]; then
    tail -40 "$log"   # what dotnet test printed instead of a summary with succeeded tests
    echo "FAILED: CfdWorkbench.$project.Tests exited 0 but reported no succeeded test"
    failed=1
  fi
done

if [ -z "${CFD_HARNESS_PART:-}" ] && ls "$root"/tests/test_*.py >/dev/null 2>&1; then
  py_status=0
  py -m unittest discover -s tests -p 'test_*.py' > "$scratch/python-unittest.log" 2>&1 || py_status=$?
  ran=$(sed -n 's/^Ran \([0-9]*\) tests\{0,1\} in .*/\1/p' "$scratch/python-unittest.log" | tail -1)
  echo "== Python unittest: ${ran:-0} ran, exit $py_status"
  if [ "$py_status" -ne 0 ] || [ "${ran:-0}" -eq 0 ]; then
    tail -30 "$scratch/python-unittest.log"
    echo "FAILED: Python unittest"
    failed=1
  fi
fi

if ! bash "$root/tools/runs-root-guard.sh" compare "$scratch/runs-root-before.txt"; then
  echo "FAILED: a test left a folder in (or removed one from) the real runs root"
  failed=1
fi

if [ "$failed" -eq 0 ]; then
  echo "TESTS-GREEN $((SECONDS - started)) s"
else
  echo "TESTS-RED $((SECONDS - started)) s"
fi
exit "$failed"
