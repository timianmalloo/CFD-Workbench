#!/usr/bin/env bash
# The checks of a join that must run on the laptop when the rest of their harness ran on a hosted runner: wall-clock budgets,
# and the checks of the real GPU (tests/laptop-checks.txt; Rulings 433 and 436). Needs a Release build. A check of the list that
# does not pass here is a red, also one that does not run, so no check is in neither place.
#
#   tools/laptop-checks.sh              runs them, one mode after the other (about 90 s)
#   tools/laptop-checks.sh --self-test  stub harnesses in a scratch folder (every join; a few seconds)
#
# Each harness log: <repo>/.tmp-readiness/laptop-<project><mode>.log. Exit 0 when each check of the list passed, else 1.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$here/join-ring.sh"   # join_ring_figures

laptop_run() {  # repo
  local root="$1" list="$1/tests/laptop-checks.txt" group project mode names exe log name rows bad=0 passed=0 total start=$SECONDS s ran=0 planned
  [ -f "$list" ] || { echo "LAPTOP-FAIL no list at $list"; return 1; }
  # project|mode|check|kind, without spaces and comments; the readiness ring runs its own kind
  rows=$(grep -v -e '^#' -e '^[[:space:]]*$' "$list" | tr -d ' \r' | grep -v '|readiness$')
  total=$(printf '%s\n' "$rows" | grep -c .)
  [ "$total" -gt 0 ] || { echo "LAPTOP-FAIL the list is empty"; return 1; }
  mkdir -p "$root/.tmp-readiness"; rm -f "$root/.tmp-readiness/laptop-figures.txt"
  unset CFD_HOSTED_RUN CFD_HARNESS_PART CFD_TEST_CHILD_WRAPPER CFDW_JOIN_RUN
  planned=$(printf '%s\n' "$rows" | cut -d'|' -f1,2 | sort -u | grep -c .)
  for group in $(printf '%s\n' "$rows" | cut -d'|' -f1,2 | sort -u); do
    project="${group%%|*}"; mode="${group#*|}"; s=$SECONDS
    names=$(printf '%s\n' "$rows" | awk -F'|' -v p="$project" -v m="$mode" '$1 == p && $2 == m { print $3 }' | paste -sd, -)
    exe="$root/tests/CfdWorkbench.$project.Tests/bin/Release/net10.0/CfdWorkbench.$project.Tests"
    [ -f "$exe.exe" ] && exe="$exe.exe"
    log="$root/.tmp-readiness/laptop-$project$mode.log"
    if [ ! -f "$exe" ]; then echo "LAPTOP-FAIL no Release $project test exe"; bad=1; continue; fi
    if [ "$mode" = - ]; then set -- ; else set -- "$mode"; fi
    (cd "$root" && CFD_TEST_ONLY="$names" CFD_REQUIRE_GPU=1 "$exe" --harness "$@") < /dev/null > "$log" 2>&1 ||
      { echo "LAPTOP-FAIL $project $mode exited $?"; bad=1; }
    grep -E '^(FIGURES|MEASURE free-drag|MEASURE plan held-drag|GPU-PATH|FAIL) ' "$log" | cut -c1-300
    join_ring_figures "$log" >> "$root/.tmp-readiness/laptop-figures.txt"
    for name in $(printf '%s' "$names" | tr ',' ' '); do
      if grep -q "^PASS $name\$" "$log" && ! grep -q "^FAIL $name " "$log"; then passed=$((passed + 1))
      else echo "LAPTOP-FAIL $name did not pass"; bad=1; fi
    done
    echo "LAPTOP-MODE $project $mode $((SECONDS - s)) s"; ran=$((ran + 1))
  done
  echo "LAPTOP-CHECKS $passed of $total passed, $((SECONDS - start)) s, modes=$ran of $planned"
  return "$bad"
}

laptop_self_test() {
  join_ring_own_environment
  local dir fails=0 rows=0 out rc
  dir=$(mktemp -d "${TMPDIR:-/tmp}/laptop-checks.XXXXXX") || return 1
  row() {  # label, wanted exit, wanted text
    out=$(laptop_run "$dir" 2>&1); rc=$?; rows=$((rows + 1))
    if [ "$rc" -eq "$2" ] && printf '%s\n' "$out" | grep -qF -e "$3"; then echo "SELFTEST PASS $1"
    else echo "SELFTEST FAIL $1: exit $rc, expected $2 with \"$3\": $(printf '%s' "$out" | tr '\n' ' ')"; fails=$((fails + 1)); fi
  }
  stub() {  # project, its lines...
    local exe="$dir/tests/CfdWorkbench.$1.Tests/bin/Release/net10.0/CfdWorkbench.$1.Tests"
    mkdir -p "$(dirname "$exe")"; printf '%s\n' '#!/usr/bin/env bash' 'echo "ARGS $* ONLY $CFD_TEST_ONLY GPU $CFD_REQUIRE_GPU"' 'cat "$0.out"; exit "$(cat "$0.rc")"' > "$exe"
    chmod +x "$exe"; echo "$2" > "$exe.rc"; shift 2; printf '%s\n' "$@" > "$exe.out"
  }
  mkdir -p "$dir/tests"
  printf '%s\n' '# a comment' 'Desktop | --a | Slow_One | timed' 'Desktop | --a | Slow_Two | timed' 'Desktop | --readiness | Frame_One | readiness' 'Analysis | - | Gpu_One | gpu' > "$dir/tests/laptop-checks.txt"
  stub Desktop 0 'PASS Slow_One' 'PASS Slow_Two'; stub Analysis 0 'PASS Gpu_One'
  row "each check of the list passes" 0 "LAPTOP-CHECKS 3 of 3 passed"
  row "the closing line has the modes that ran, of those that were to run" 0 "modes=2 of 2"
  rows=$((rows + 1))
  if grep -q "^ARGS --harness --a ONLY Slow_One,Slow_Two GPU 1$" "$dir/.tmp-readiness/laptop-Desktop--a.log" &&
    grep -q "^ARGS --harness ONLY Gpu_One GPU 1$" "$dir/.tmp-readiness/laptop-Analysis-.log"; then echo "SELFTEST PASS a mode gets its checks, and the GPU is asked for"
  else echo "SELFTEST FAIL a mode gets its checks, and the GPU is asked for"; fails=$((fails + 1)); fi
  stub Desktop 0 'PASS Slow_One'; row "a check that does not run is a red" 1 "LAPTOP-FAIL Slow_Two did not pass"
  stub Desktop 0 'PASS Slow_One' 'SKIP Slow_Two laptop-only'; row "a check that is left out here too is a red" 1 "LAPTOP-FAIL Slow_Two did not pass"
  stub Desktop 1 'PASS Slow_One' 'FAIL Slow_Two BudgetException: 2 of 3'; row "a check that fails is a red" 1 "FAIL Slow_Two BudgetException"
  stub Desktop 0 'PASS Slow_One' 'PASS Slow_TwoAndMore'; row "a longer name is not the check" 1 "LAPTOP-FAIL Slow_Two did not pass"
  stub Desktop 3 'PASS Slow_One' 'PASS Slow_Two'; row "a harness that ends badly is a red" 1 "LAPTOP-FAIL Desktop --a exited 3"
  stub Desktop 0 'PASS Slow_One' 'PASS Slow_Two'; rm -r "$dir/tests/CfdWorkbench.Analysis.Tests"; row "a harness that is not built is a red" 1 "no Release Analysis test exe"
  echo '# only a comment' > "$dir/tests/laptop-checks.txt"; row "an empty list is a red" 1 "the list is empty"
  rm -rf "$dir"
  if [ "$rows" -ne 10 ]; then echo "SELFTEST FAIL $rows of 10 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $rows rows, $fails red"
  [ "$fails" -eq 0 ]
}

if [ "${1:-}" = --self-test ]; then laptop_self_test; exit $?; fi
laptop_run "$(cd "$here/.." && pwd -P)"
