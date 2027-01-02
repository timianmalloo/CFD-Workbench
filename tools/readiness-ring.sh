#!/usr/bin/env bash
# The join's readiness-ring step (docs/coordination/join.json checks, after tools/join-ring.sh). Ruling 297: on every join
# that is not docs-only (Ruling 89's rule, join_ring_decide), run the readiness tier of every test harness that has one, in
# Release: Core and Analysis in parts beside each other, then Desktop alone, because it measures frame times. Fail the join on
# a readiness FAIL whose exact check name is not in tests/readiness-known-failures.txt. READINESS-MISS and SKIP lines are
# reported, never failing (Ruling 81). tools/run-tests.sh never spawns this ring (m12b-points 12.3); the join's test ring
# builds the exe first, and an exe older than HEAD's build inputs fails here instead of running stale code. A harness
# still running after READINESS_TIMEOUT_S is killed with its process tree and fails the join, whatever its log says.
# While a join holds the machine, only the join's own ring runs (join_ring_may_start): this one builds nothing, but it
# starts the harness.
#
#   tools/readiness-ring.sh              run, or skip, the ring for the current HEAD
#   tools/readiness-ring.sh --self-test  planted logs, a stubbed harness and scratch repos (every join and push; its output
#                                        says how long it took: 91 to 112 s beside other work on the ARM64 laptop)
#
#   tools/readiness-ring.sh --kill-part  the one part of the self-test that Windows has for itself (readiness_kill_tree), about 5 s: a
#                                        join that takes the self-test from its hosted run still runs this here (tools/join_hosted.py)
#
# The last line gives the wall time and the counts of each harness. tests/test_harness_modes.py fails when a harness has a
# readiness mode that is not named here.
#
# Logs: $READINESS_LOG_DIR/readiness.log (Desktop) and readiness-<project>-<part>.log, default <repo>/.tmp-readiness/ (git-ignored; outside .tmp-tests, which
# run-tests.sh deletes). Bash 3.2-safe. Exit 0 when the ring passes or skips, else 1.

READINESS_HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$READINESS_HERE/join-ring.sh"

# The known-failures file's entry count. Changing the file changes this pin in the same reviewed diff (Ruling 297: the
# file only shrinks, except by an owner ruling).
READINESS_KNOWN_PIN=1
READINESS_EXE_DIR="tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
# The harness's wall-clock limit: about 3x the measured ring walls of 130-135 s (docs/proof/track-v-join-hardening). It
# is assigned here, never read from the environment, so no inherited variable changes it on a real join.
READINESS_TIMEOUT_S=420
# The harnesses whose readiness tier runs before Desktop, each with its number of parts. All parts run beside each other.
READINESS_BESIDE="Core:3 Analysis:2"

# Entry lines of a known-failures file: not blank, not a # comment.
readiness_known_lines() {
  grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$' "$1" || true
}

# The check names (field 1, trimmed) of a known-failures file, one per line.
readiness_known_names() {
  readiness_known_lines "$1" | awk -F'|' '{ gsub(/^[ \t]+|[ \t\r]+$/, "", $1); print $1 }'
}

# known-file, repository root, pin. Each entry is `name | reason | clearing track | Ruling NN`, every field non-empty,
# and NN is a heading in the ruling register under the root, in any of its volumes (C4); the entry count equals the pin.
readiness_known_check() {
  local file="$1" root="$2" pin="$3" bad=0 count=0 line name reason track ruling extra py="" out rc
  if [ ! -f "$file" ]; then echo "READINESS-FAIL known-failures file missing: $file"; return 1; fi
  # The register is validated first, whether the file has entries or none.
  py=$(bash "$READINESS_HERE/ensure-python.sh" --check) || { echo "READINESS-FAIL $py"; return 1; }
  out=$($py "$READINESS_HERE/../docs/ai-forward-pack/scripts/coord_rulings.py" --root "$root" check 2>&1) || {
    echo "READINESS-FAIL the register cannot be read: $out"; return 1; }
  while IFS= read -r line; do
    count=$((count + 1))
    IFS='|' read -r name reason track ruling extra <<< "$line"
    name=$(printf '%s' "$name" | sed 's/^[[:space:]]*//;s/[[:space:]]*$//')
    reason=$(printf '%s' "$reason" | sed 's/^[[:space:]]*//;s/[[:space:]]*$//')
    track=$(printf '%s' "$track" | sed 's/^[[:space:]]*//;s/[[:space:]]*$//')
    ruling=$(printf '%s' "$ruling" | sed 's/^[[:space:]]*//;s/[[:space:]]*$//')
    if [ -z "$name" ] || [ -z "$reason" ] || [ -z "$track" ] || [ -n "$extra" ]; then
      echo "READINESS-FAIL known-failures line needs name | reason | clearing track | Ruling NN: $line"; bad=1; continue
    fi
    case "$ruling" in
      "Ruling "[0-9]*) ;;
      *) echo "READINESS-FAIL known-failures line cites no ruling: $line"; bad=1; continue;;
    esac
    # coord_rulings reads every volume. Exit 1 is "not a heading"; anything else is "not checked", never read as 1.
    out=$($py "$READINESS_HERE/../docs/ai-forward-pack/scripts/coord_rulings.py" --root "$root" has "${ruling#Ruling }" 2>&1)
    rc=$?
    if [ "$rc" -eq 1 ]; then
      echo "READINESS-FAIL known-failures line cites ${ruling}, which is not a heading in the register of $root"; bad=1
    elif [ "$rc" -ne 0 ]; then
      echo "READINESS-FAIL the register cannot be read for ${ruling} (exit $rc): $out"; bad=1
    fi
  done < <(readiness_known_lines "$file")
  if [ "$count" -ne "$pin" ]; then
    echo "READINESS-FAIL known-failures file has $count entries; the pin (READINESS_KNOWN_PIN) is $pin"; bad=1
  fi
  return "$bad"
}

# log, harness exit status, known-file, end marker (default SPLIT-PARTS, the Desktop harness's). Prints the MISS, SKIP and
# FAIL lines and one summary line.
readiness_verdict() {
  local log="$1" status="$2" known="$3" marker="${4:-SPLIT-PARTS}" bad=0 names pass fails name line
  if [ ! -s "$log" ]; then echo "READINESS-FAIL no ring log at $log"; return 1; fi
  names=$(readiness_known_names "$known")
  grep -e '^READINESS-MISS ' -e '^SKIP ' "$log" || true
  pass=$(grep -c '^PASS ' "$log" || true)
  fails=$(grep -c '^FAIL ' "$log" || true)
  while IFS= read -r line; do
    [ -n "$line" ] || continue
    name=$(printf '%s\n' "$line" | awk '{ print $2 }')
    if [ -n "$name" ] && printf '%s\n' "$names" | grep -qxF -e "$name"; then echo "READINESS-LISTED-FAIL $name"
    else echo "READINESS-NEW-FAIL $line"; bad=1
    fi
  done < <(grep '^FAIL ' "$log" || true)
  if ! grep -q "^$marker " "$log"; then echo "READINESS-FAIL the log has no end marker ($marker): the harness did not finish"; bad=1; fi
  if [ "$pass" -eq 0 ]; then echo "READINESS-FAIL the log has zero PASS lines"; bad=1; fi
  if [ "$status" -ne 0 ] && [ "$fails" -eq 0 ]; then echo "READINESS-FAIL the harness exited $status with no FAIL line"; bad=1; fi
  echo "READINESS-COUNTS pass=$pass fail=$fails miss=$(grep -c '^READINESS-MISS ' "$log" || true) skip=$(grep -c '^SKIP ' "$log" || true) exit=$status"
  return "$bad"
}

# known-file, log... Prints a LISTED-STALE line for each listed check that passed or that no log names.
readiness_listed_stale() {
  local known="$1" name
  shift
  while IFS= read -r name; do
    [ -n "$name" ] || continue
    if awk -v n="$name" '$1 == "PASS" && $2 == n { found = 1 } END { exit !found }' "$@"; then
      echo "LISTED-STALE $name passed"
    elif ! awk -v n="$name" '($1 == "FAIL" || $1 == "SKIP" || $1 == "READINESS-MISS") && $2 == n { found = 1 } END { exit !found }' "$@"; then
      echo "LISTED-STALE $name did not appear"
    fi
  done < <(readiness_known_names "$known")
}

# root, project. Prints the path of the Release test exe of a harness that runs before Desktop.
readiness_exe() {
  local exe="$1/tests/CfdWorkbench.$2.Tests/bin/Release/net10.0/CfdWorkbench.$2.Tests"
  if [ -f "$exe.exe" ]; then echo "$exe.exe"; else echo "$exe"; fi
}

# root, project, exe. Says why the exe cannot be run, and returns 1.
readiness_ready() {
  local root="$1" project="$2" exe="$3" stale
  if [ ! -f "$exe" ]; then echo "READINESS-FAIL no Release $project test exe at $exe (the join's test ring builds it)"; return 1; fi
  stale=$(readiness_stale_input "$root" "$exe" "$project")
  if [ -n "$stale" ]; then echo "READINESS-FAIL the $project test exe is older than HEAD's build input $stale"; return 1; fi
}

# root, folder of a project. Prints it and the folder of each project that it references, at any depth.
readiness_project_folders() {
  local name
  echo "$2"
  for name in $(sed -n 's/<ProjectReference/\n&/g;p' "$1/$2"/*.csproj 2>/dev/null | sed -n 's/^<ProjectReference Include="[^"]*\/\([^"/]*\)\.csproj".*/\1/p'); do
    readiness_project_folders "$1" "src/$name"
  done
}

# root, exe, project. Prints the first build input under the test project's graph that is newer than the newest build
# output beside the exe; prints nothing when the build is current. Every file but *.md counts as an input, so an unknown
# input type can only fail the ring, never let a stale exe run.
readiness_stale_input() {
  local root="$1" exe="$2" project="$3" newest folders
  # Desktop references every product project. A build leaves the exe of another harness alone when only a project outside its
  # graph, or a fixture that is copied and not compiled, has changed.
  case "$project" in
    Desktop) folders="src tests/CfdWorkbench.Desktop.Tests tests/Shared";;
    Core) folders="$(readiness_project_folders "$root" tests/CfdWorkbench.Core.Tests) tests/Shared/LoopbackServer.cs";;
    *) folders="$(readiness_project_folders "$root" "tests/CfdWorkbench.$project.Tests") tests/Shared";;
  esac
  newest=$(ls -t "$exe" "$(dirname "$exe")"/*.dll 2>/dev/null | head -1)
  (cd "$root" && find $folders tests/HarnessTests.cs tests/Directory.Build.props \
      global.json Directory.Build.props Directory.Packages.props \
      \( -name bin -o -name obj -o -path 'tests/CfdWorkbench.*.Tests/Fixtures' \) -prune -o -type f ! -name '*.md' -newer "$newest" -print 2>/dev/null | head -1)
}

# pid, the leader of its own process group. Kills the group and, on Git bash, the Windows PID tree from
# /proc/<pid>/winpid. taskkill //T reaches native children (the harness's child processes), whose Windows parent chain
# is intact; the group reaches Git bash and POSIX descendants, whose Windows parent chain a Git bash exec breaks.
readiness_kill_tree() {
  local pid="$1"
  if [ -r "/proc/$pid/winpid" ]; then taskkill //T //F //PID "$(cat "/proc/$pid/winpid")" > /dev/null 2>&1; fi
  kill -9 -- "-$pid" 2> /dev/null
  return 0
}

# limit (s), log, dir, command... Runs the command in dir, its output in log, and returns its exit status. Past the
# limit it kills the command's process tree, sets READINESS_TIMED_OUT=1 and returns 1. No GNU timeout; Bash 3.2-safe.
readiness_run_bounded() {
  local limit="$1" log="$2" dir="$3" pid start monitor=
  shift 3
  READINESS_TIMED_OUT=0
  case $- in *m*) monitor=1;; esac
  set -m   # job control: the command starts as the leader of its own process group, so the kill reaches all of it
  (cd "$dir" && "$@") < /dev/null > "$log" 2>&1 &
  pid=$!
  [ -n "$monitor" ] || set +m
  start=$SECONDS
  while kill -0 "$pid" 2> /dev/null; do
    if [ $((SECONDS - start)) -ge "$limit" ]; then
      readiness_kill_tree "$pid"; wait "$pid" 2> /dev/null; READINESS_TIMED_OUT=1; return 1
    fi
    sleep 1
  done
  wait "$pid"
}

# A hung program that started a program of its own: both must be dead after the limit. The inner one is out of reach of the process
# group on Windows, so there only taskkill ends it.
readiness_kill_part() {
  local dir py inner alive=0
  py=$(bash "$READINESS_HERE/ensure-python.sh" --check) || { echo "KILL-PART red: $py"; return 1; }
  dir=$(mktemp -d "${TMPDIR:-/tmp}/readiness-kill.XXXXXX") || return 1
  printf '%s\n' 'import subprocess, sys, time' 'child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(60)"])' \
    'open("inner", "w").write(str(child.pid))' 'time.sleep(60)' > "$dir/hang.py"
  readiness_run_bounded 3 "$dir/log" "$dir" $py hang.py
  inner=$(cat "$dir/inner" 2>/dev/null)
  sleep 1
  if [ -r /proc/self/winpid ]; then ps -W | awk -v pid="$inner" '{ sub(/^[A-Z] /, "") } $4 == pid { found = 1 } END { exit !found }' && alive=1
  else kill -0 "$inner" 2>/dev/null && alive=1; fi
  if [ "$alive" -eq 1 ] && [ -r /proc/self/winpid ]; then taskkill //F //PID "$inner" > /dev/null 2>&1; fi
  rm -rf "$dir"
  if [ "${READINESS_TIMED_OUT:-0}" -ne 1 ] || [ -z "$inner" ] || [ "$alive" -eq 1 ]; then
    echo "KILL-PART red: limit reached ${READINESS_TIMED_OUT:-0}, the inner program ${inner:-was not started}, alive $alive"; return 1
  fi
  echo "KILL-PART a hung program and the one that it started are dead after the limit"
}

# root. The join ends in a push: red unless git runs the committed pre-push hook in this clone (PUSH-RANGE).
readiness_push_hook() {
  local py out
  py=$(bash "$READINESS_HERE/ensure-python.sh" --check) || { echo "READINESS-FAIL $py"; return 1; }
  out=$($py "$READINESS_HERE/check-push-range.py" --check-active --root "$1" 2>&1) || { echo "READINESS-FAIL $out"; return 1; }
  # For the reader of the join: each exception that this push adds, with its reason.
  $py "$READINESS_HERE/check-push-range.py" --new-exceptions --root "$1" || { echo "READINESS-FAIL the exceptions cannot be read"; return 1; }
}

readiness_main() {
  local root verdict
  root="${READINESS_ROOT:-$(cd "$READINESS_HERE/.." && pwd -P)}"
  # A docs-only join is pushed too, so this stands before the skip.
  if ! readiness_push_hook "$root"; then join_ring_recovery; return 1; fi
  verdict=$(join_ring_decide "$root")
  case "$verdict" in
    skip*) echo "READINESS-SKIPPED docs-only: ${verdict#skip }"; return 0;;
  esac
  if ! join_ring_may_start "$root" || ! readiness_run "$root"; then join_ring_recovery; return 1; fi
}

# root, project, exe, known-file, log, part (k/n, absent for the whole). Runs the readiness tier of one harness, or a part of it,
# and prints its verdict, then one READINESS-MODE line.
readiness_one() {
  local root="$1" project="$2" exe="$3" known="$4" log="$5" part="${6:-}" start=$SECONDS status wall marker=SPLIT-PARTS bad=0 out
  [ "$project" = Desktop ] || marker=RESULT
  readiness_run_bounded "$READINESS_TIMEOUT_S" "$log" "$root" "$exe" --harness --readiness ${part:+--part=$part}
  status=$?; wall=$((SECONDS - start))
  echo "READINESS-WALL $wall s, $project${part:+ part $part}, log $log"
  if [ "$READINESS_TIMED_OUT" -eq 1 ]; then
    # D2: a timeout fails the join whatever the log says.
    echo "READINESS-FAIL timeout after $READINESS_TIMEOUT_S s: the $project harness and its child processes were killed"
    echo "READINESS-MODE $project $wall s timeout"; return 1
  fi
  out=$(readiness_verdict "$log" "$status" "$known" "$marker") || bad=1
  printf '%s\n' "$out"
  echo "READINESS-MODE $project $wall s$(printf '%s\n' "$out" | sed -n 's/^READINESS-COUNTS//p')"
  return "$bad"
}

# stdin: the verdicts. Prints one entry for each harness: the wall time of its longest part and the sums of its counts.
readiness_summary() {
  awk '$1 == "READINESS-MODE" {
      if (!($2 in wall)) { order[++n] = $2; wall[$2] = 0 }
      if ($3 + 0 > wall[$2]) wall[$2] = $3 + 0
      if ($5 == "timeout") late[$2] = " timeout"
      for (i = 5; i <= NF; i++) { split($i, f, "="); sum[$2, f[1]] += f[2] }
    }
    END { for (i = 1; i <= n; i++) { p = order[i]
      printf " | %s %d s pass=%d fail=%d miss=%d skip=%d%s", p, wall[p], sum[p, "pass"], sum[p, "fail"], sum[p, "miss"], sum[p, "skip"], late[p] } }'
}

readiness_run() {  # repo
  local root="$1" exe known log start project dir pids="" pid bad=0 name part parts planned=1
  known="$root/tests/readiness-known-failures.txt"
  readiness_known_check "$known" "$root" "$READINESS_KNOWN_PIN" || return 1
  exe="$root/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests.exe"
  [ -f "$exe" ] || exe="$root/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests"
  readiness_ready "$root" Desktop "$exe" || return 1
  for project in $READINESS_BESIDE; do
    project="${project%:*}"
    readiness_ready "$root" "$project" "$(readiness_exe "$root" "$project")" || return 1
  done
  dir="${READINESS_LOG_DIR:-$root/.tmp-readiness}"; log="$dir/readiness.log"
  mkdir -p "$dir"
  rm -f "$log" "$dir"/readiness-*.log "$dir"/readiness-*.verdict
  # The same selector and probe variables run-tests.sh clears, so an inherited shell cannot narrow the ring.
  unset CFD_TEST_ONLY CFD_NATIVE_CAPABILITY_PROBE CFD_DESKTOP_SLOTS_BASELINE CFD_TEST_CHILD_WRAPPER \
        CFD_FORCE_HEAP_CORRUPTION CFD_COMPARE_ENCODE_TIMING CFD_SF2_TIMING CFD_VERTICES_GC_PROBE CFDW_JOIN_RUN
  # How many harness runs there are to be, fixed before the first starts: Desktop and each part of the others.
  for project in $READINESS_BESIDE; do planned=$((planned + ${project#*:})); done
  start=$SECONDS
  for project in $READINESS_BESIDE; do
    parts="${project#*:}"; project="${project%:*}"; part=1
    while [ "$part" -le "$parts" ]; do
      name="$dir/readiness-$project-$part"
      readiness_one "$root" "$project" "$(readiness_exe "$root" "$project")" "$known" "$name.log" "$part/$parts" > "$name.verdict" 2>&1 &
      pids="$pids $!"; part=$((part + 1))
    done
  done
  for pid in $pids; do wait "$pid" || bad=1; done
  readiness_one "$root" Desktop "$exe" "$known" "$log" > "$dir/readiness-desktop.verdict" 2>&1 || bad=1
  cat "$dir"/readiness-*.verdict | grep -v '^READINESS-MODE '
  grep '^FIGURES ' "$log" >> "$dir/laptop-figures.txt"   # beside those of tools/join-ring.sh, for the audit entry of the join
  readiness_listed_stale "$known" "$dir"/readiness*.log
  echo "READINESS-RING $((SECONDS - start)) s$(cat "$dir"/readiness-*.verdict | readiness_summary) | modes=$(cat "$dir"/readiness-*.verdict | grep -c '^READINESS-MODE ') of $planned"
  return "$bad"
}

# repo. Writes a stub for each harness that runs beside the others: it prints its out.txt and exits with its rc.txt.
readiness_plant_beside() {
  local project exe
  for project in $READINESS_BESIDE; do
    project="${project%:*}"
    exe="$1/tests/CfdWorkbench.$project.Tests/bin/Release/net10.0/CfdWorkbench.$project.Tests"
    mkdir -p "$(dirname "$exe")"
    printf '%s\n' '#!/usr/bin/env bash' 'd=$(dirname "$0")' 'echo "$*" >> "$d/started"' 'cat "$d/out.txt"' \
      'exit "$(cat "$d/rc.txt" 2>/dev/null || echo 0)"' > "$exe"
    chmod +x "$exe"
    printf '%s\n' "PASS $project" 'RESULT failures=0' > "$(dirname "$exe")/out.txt"
  done
}

# Two groups of rows for the harnesses beside Desktop, with the expect of readiness_self_test and a scratch repo each.
harness_rows() {
  local core="$repo/tests/CfdWorkbench.Core.Tests/bin/Release/net10.0" analysis="$repo/tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0"
  readiness_main > /dev/null 2>&1
  expect "Core was started with --harness --readiness, each part once" 0 "1/3 2/3 3/3 " readiness_parts_started "$core/started"
  expect "Analysis was started with --harness --readiness, each part once" 0 "1/2 2/2 " readiness_parts_started "$analysis/started"
  expect "the last line has the time and the counts of each harness" 0 "" \
    readiness_last_line 'READINESS-RING [0-9]+ s \| Analysis [0-9]+ s pass=2 .*\| Core [0-9]+ s pass=3 .*\| Desktop [0-9]+ s pass=1 .*\| modes=6 of 6$'
  printf '%s\n' 'PASS A' 'FAIL Analysis_New E: x' 'RESULT failures=1' > "$analysis/out.txt"; echo 1 > "$analysis/rc.txt"
  expect "a new FAIL of Analysis fails the ring" 1 "READINESS-NEW-FAIL FAIL Analysis_New" readiness_main
  printf '%s\n' 'RESULT failures=0' > "$analysis/out.txt"; echo 0 > "$analysis/rc.txt"
  expect "a harness that runs no check fails the ring" 1 "READINESS-FAIL the log has zero PASS lines" readiness_main
  printf '%s\n' 'PASS A' > "$analysis/out.txt"
  expect "a harness that stops before its last line fails the ring" 1 "no end marker (RESULT)" readiness_main
}

build_rows() {
  local core="$repo/tests/CfdWorkbench.Core.Tests/bin/Release/net10.0"
  mv "$core" "$core.away"
  expect "a harness that is not built fails the ring" 1 "no Release Core test exe" readiness_main
  mv "$core.away" "$core"
  # A build changes an exe only for the projects that it references.
  mkdir -p "$repo/src/CfdWorkbench.Core" "$repo/src/CfdWorkbench.Cli"
  echo '<Project><ProjectReference Include="../../src/CfdWorkbench.Core/CfdWorkbench.Core.csproj" /></Project>' > "$repo/tests/CfdWorkbench.Core.Tests/x.csproj"
  touch -t 200001010000 "$repo/tests/CfdWorkbench.Core.Tests/x.csproj"
  touch -t 203001010000 "$repo/src/CfdWorkbench.Cli/C.cs"
  expect "an input outside its projects does not make the Core exe stale" 0 "" readiness_ready "$repo" Core "$core/CfdWorkbench.Core.Tests"
  touch -t 203001010000 "$repo/src/CfdWorkbench.Core/B.cs"
  expect "an input of a referenced project makes the Core exe stale" 1 "older than HEAD's build input src/CfdWorkbench.Core/B.cs" readiness_ready "$repo" Core "$core/CfdWorkbench.Core.Tests"
  rm -r "$repo/src/CfdWorkbench.Core" "$repo/src/CfdWorkbench.Cli"
  touch -t 203001010000 "$repo/tests/CfdWorkbench.Analysis.Tests/New.cs"
  expect "the ring fails when a harness beside Desktop is older than its inputs" 1 \
    "the Analysis test exe is older than HEAD's build input tests/CfdWorkbench.Analysis.Tests/New.cs" readiness_main
  expect "then the ring starts no harness" 0 "" find "$repo/tests" -name started -exec false {} +
}

# file with the arguments of each start. Prints the parts that were started, in order.
readiness_parts_started() { sed -n 's/^--harness --readiness --part=//p' "$1" | sort | tr '\n' ' '; }

# extended regular expression. Runs the ring; passes when its last line matches.
readiness_last_line() {
  local line
  line=$(readiness_main | tail -1)
  echo "$line"
  printf '%s\n' "$line" | grep -qE "^$1"
}

readiness_self_test() {
  local dir fails=0 total=0 out rc known rulings r gc saved_n saved_pin began=$SECONDS beside=0 repo plan name wanted ran restore="RECOVERY 2: when docs/docs-index.js is the one modified file"
  join_ring_own_environment   # the rows set the join's variables themselves
  dir=$(mktemp -d "${TMPDIR:-/tmp}/readiness-ring-test.XXXXXX") || return 1
  # expect <label> <want exit> <text the output must contain, or ""> <command...>
  expect() {
    local label="$1" want="$2" text="$3"; shift 3
    out=$("$@" 2>&1); rc=$?; total=$((total + 1))
    if [ "$rc" -ne "$want" ]; then echo "SELFTEST FAIL $label: exit $rc, expected $want: $(printf '%s' "$out" | tr '\n' ' ')"; fails=$((fails + 1))
    elif [ -n "$text" ] && ! printf '%s\n' "$out" | grep -qF -e "$text"; then echo "SELFTEST FAIL $label: no \"$text\" in: $(printf '%s' "$out" | tr '\n' ' ')"; fails=$((fails + 1))
    else echo "SELFTEST PASS $label"
    fi
  }
  plant() { printf '%s\n' "$@" > "$dir/log"; }
  mkdir -p "$dir/root/docs/notes"; rulings="$dir/root/docs/notes/rulings.md"; printf '%s\n' '### Ruling 81 — x' '### Ruling 297 — y' '### Ruling 298 — z' > "$rulings"
  known="$dir/known.txt"; printf '%s\n' '# name | reason | clearing track | Ruling NN' 'Readiness_Listed | slow on ARM64 | N2 | Ruling 297' > "$known"

  # The verdict on planted logs (C3).
  plant 'PASS A' 'FAIL Readiness_New Exception: slow' 'SPLIT-PARTS x'
  expect "a new FAIL fails" 1 "READINESS-NEW-FAIL FAIL Readiness_New" readiness_verdict "$dir/log" 1 "$known"
  plant 'PASS A' 'FAIL Readiness_Listed Exception: slow' 'SPLIT-PARTS x'
  expect "a listed FAIL passes" 0 "READINESS-LISTED-FAIL Readiness_Listed" readiness_verdict "$dir/log" 1 "$known"
  plant 'PASS A' 'READINESS-MISS Readiness_Orbit value_ms=40 load=not-recorded' 'SKIP B windows-only' 'FAIL Readiness_Listed E: x' 'SPLIT-PARTS x'
  expect "a MISS passes and is reported" 0 "READINESS-MISS Readiness_Orbit" readiness_verdict "$dir/log" 1 "$known"
  expect "a SKIP is reported" 0 "SKIP B windows-only" readiness_verdict "$dir/log" 1 "$known"
  expect "a missing ring log fails" 1 "no ring log" readiness_verdict "$dir/absent.log" 0 "$known"
  plant 'PASS A' 'FAIL Readiness_Listed E: x'
  expect "a log with no end marker fails" 1 "no end marker" readiness_verdict "$dir/log" 1 "$known"
  plant 'FAIL Readiness_Listed E: x' 'SPLIT-PARTS x'
  expect "a log with zero PASS lines fails" 1 "zero PASS lines" readiness_verdict "$dir/log" 1 "$known"
  plant 'PASS A' 'PASS Readiness_Listed' 'SPLIT-PARTS x'
  expect "a non-zero exit with no FAIL line fails" 1 "exited 134 with no FAIL line" readiness_verdict "$dir/log" 134 "$known"
  plant 'PASS A' 'FAIL Readiness_ListedTwo E: x' 'FAIL Readiness_Liste E: x' 'SPLIT-PARTS x'
  expect "a FAIL sharing only a prefix with a listed name fails" 1 "READINESS-NEW-FAIL FAIL Readiness_ListedTwo" readiness_verdict "$dir/log" 1 "$known"
  plant 'PASS A' 'PASS Readiness_Listed' 'SPLIT-PARTS x'
  expect "a listed check that passed prints LISTED-STALE" 0 "LISTED-STALE Readiness_Listed passed" readiness_listed_stale "$known" "$dir/log"
  plant 'PASS A' 'SPLIT-PARTS x'
  expect "a listed check that did not appear prints LISTED-STALE" 0 "LISTED-STALE Readiness_Listed did not appear" readiness_listed_stale "$known" "$dir/log"

  # The known-failures file (C4).
  expect "a well-formed known-failures line holds" 0 "" readiness_known_check "$known" "$dir/root" 1
  printf '%s\n' 'Readiness_X | slow | N2 | Ruling 999' > "$dir/bad1"
  expect "a line citing a ruling that is not in the register fails" 1 "Ruling 999, which is not a heading" readiness_known_check "$dir/bad1" "$dir/root" 1
  printf '%s\n' 'Readiness_X | slow |  | Ruling 297' > "$dir/bad2"
  expect "a line without a clearing track fails" 1 "needs name | reason | clearing track" readiness_known_check "$dir/bad2" "$dir/root" 1
  expect "a line count off the pin fails" 1 "the pin (READINESS_KNOWN_PIN) is 0" readiness_known_check "$known" "$dir/root" 0
  r="$(cd "$READINESS_HERE/.." && pwd -P)"
  rm -rf "$dir/split"; mkdir -p "$dir/split/docs/notes"; printf '%s\n' '# none' > "$dir/none"
  expect "no entries: a register that cannot be read still fails" 1 "RULINGS-VOLUME-MISSING" readiness_known_check "$dir/none" "$dir/split" 0
  expect "the committed file's rulings exist and its count is the pin ($READINESS_KNOWN_PIN)" 0 "" \
    readiness_known_check "$r/tests/readiness-known-failures.txt" "$r" "$READINESS_KNOWN_PIN"
  # A register in volumes (RULINGS-READERS-CLOSED): a missing volume is named, never read as "not a heading".
  "$(bash "$READINESS_HERE/ensure-python.sh" --check)" -c 'import sys; sys.path.insert(0, sys.argv[1]); from pathlib import Path
import coord_rulings as c
c.fixture(Path(sys.argv[2]), c.fixture_volume(1, 297), c.fixture_volume(2, 298))' "$r/docs/ai-forward-pack/scripts" "$dir/split"
  printf '%s\n' 'Readiness_X | slow | N2 | Ruling 298' > "$dir/second"
  expect "a ruling of volume 2 is found" 0 "" readiness_known_check "$dir/second" "$dir/split" 1
  rm "$dir/split/docs/notes/rulings-2.md"
  expect "a missing volume 2 is named" 1 "RULINGS-VOLUME-MISSING  docs/notes/rulings-2.md" readiness_known_check "$dir/second" "$dir/split" 1
  rm "$dir/split/docs/notes/rulings.md"
  expect "a missing volume 1 is named" 1 "RULINGS-VOLUME-MISSING  docs/notes/rulings.md" readiness_known_check "$dir/second" "$dir/split" 1

  # The whole step against scratch repos and a stubbed harness.
  READINESS_HOOKS="$(cd "$READINESS_HERE/hooks" && { pwd -W 2>/dev/null || pwd -P; })"
  make_repo() {  # <repo>: one commit with the files the step reads; the stub exes are written after the inputs
    mkdir -p "$1/src" "$1/docs/notes" "$1/tests" "$1/$READINESS_EXE_DIR"
    readiness_plant_beside "$1"
    git init -q "$1"; git -C "$1" config user.email t@t; git -C "$1" config user.name t; git -C "$1" config commit.gpgsign false
    git -C "$1" config core.autocrlf false; git -C "$1" config core.hooksPath "$READINESS_HOOKS"
    echo 'class A {}' > "$1/src/A.cs"; cp "$rulings" "$1/docs/notes/rulings.md"
    cp "$known" "$1/tests/readiness-known-failures.txt"   # one entry, Readiness_Listed; the steps below run with pin 1
    git -C "$1" add -A; git -C "$1" commit -qm base
    touch -t 200001010000 "$1/src/A.cs"
    # The stub harness. With a `hang` file it starts a background grandchild, then hangs for 30 s: that bound is the hang
    # case's own watchdog, so a step without the timeout returns (and the case fails) long before the CI job limit.
    printf '%s\n' '#!/usr/bin/env bash' 'd=$(dirname "$0")' 'echo "$*" > "$d/started"' 'cat "$d/out.txt" 2>/dev/null' \
      'if [ -f "$d/hang" ]; then sleep 60 & echo "$!" > "$d/grandchild"; sleep 30; fi' 'exit "$(cat "$d/rc.txt" 2>/dev/null || echo 0)"' \
      > "$1/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests"
    chmod +x "$1/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests"
    printf '%s\n' 'PASS A' 'FIGURES Frame 1; 2; 3' 'READINESS-MISS Readiness_Orbit load=not-recorded' 'SPLIT-PARTS x' > "$1/$READINESS_EXE_DIR/out.txt"
  }
  # The push gate's whole self-test runs here; tools/check-docs.py runs its light part.
  expect "the push gate refuses what it must (tools/check-push-range.py)" 0 "PUSH-RANGE self-test ok" \
    "$(bash "$READINESS_HERE/ensure-python.sh" --check)" "$READINESS_HERE/check-push-range.py" --self-test
  expect "the merge driver of the defect register gets a Python that runs (tools/install-merge-drivers.sh)" 0 "4 rows, 0 red" \
    bash "$READINESS_HERE/install-merge-drivers.sh" --self-test
  expect "a hung program of Windows is ended with the one that it started" 0 "KILL-PART a hung program" bash "${BASH_SOURCE[0]}" --kill-part
  # N is a constant on a real join: an inherited variable of the same name does not change it (D3).
  expect "an inherited READINESS_TIMEOUT_S does not change N (420 s)" 0 "N=420" \
    env READINESS_TIMEOUT_S=5 bash -c '. "$1"; echo "N=$READINESS_TIMEOUT_S"' sourced "${BASH_SOURCE[0]}"
  saved_n="$READINESS_TIMEOUT_S"; saved_pin="$READINESS_KNOWN_PIN"
  READINESS_TIMEOUT_S=30; READINESS_KNOWN_PIN=1
  run_rows() {
    expect "a current exe runs the ring and passes" 0 "READINESS-WALL" readiness_main
    expect "the stub was started with --harness --readiness" 0 "--harness --readiness" cat "$repo/$READINESS_EXE_DIR/started"
    expect "the ring log is kept under .tmp-readiness" 0 "SPLIT-PARTS" cat "$repo/.tmp-readiness/readiness.log"
    expect "the figures of a readiness check go beside the laptop's" 0 "FIGURES Frame 1; 2; 3" cat "$repo/.tmp-readiness/laptop-figures.txt"
    # A hung harness (D1, D2): its log passes on its own, yet the timeout fails the join and kills the process tree.
    printf '%s\n' 'PASS A' 'FAIL Readiness_Listed E: x' 'SPLIT-PARTS x' > "$repo/$READINESS_EXE_DIR/out.txt"
    touch "$repo/$READINESS_EXE_DIR/hang"; READINESS_TIMEOUT_S=3
    expect "a hung harness fails the join with the timeout line" 1 "READINESS-FAIL timeout after 3 s" readiness_main
    expect "the hung harness's log alone would pass" 0 "READINESS-LISTED-FAIL Readiness_Listed" \
      readiness_verdict "$repo/.tmp-readiness/readiness.log" 0 "$repo/tests/readiness-known-failures.txt"
    expect "the hung harness started its grandchild" 0 "" test -s "$repo/$READINESS_EXE_DIR/grandchild"
    gc=$(cat "$repo/$READINESS_EXE_DIR/grandchild" 2>/dev/null)
    expect "the timeout leaves the grandchild dead" 1 "" kill -0 "$gc"
    kill "$gc" 2>/dev/null   # alive only under a mutant; never leak it into the CI job
    rm -f "$repo/$READINESS_EXE_DIR/hang"
    rm -f "$repo/$READINESS_EXE_DIR/started"; touch -t 203001010000 "$repo/src/A.cs"
    expect "a test exe older than HEAD's build fails" 1 "older than HEAD's build input src/A.cs" readiness_main
    expect "a stale exe is never started" 1 "" test -f "$repo/$READINESS_EXE_DIR/started"
    expect "a red step says how to restore the index" 1 "$restore" readiness_main
  }
  docs_rows() {
    git -C "$repo" checkout -qb side; mkdir -p "$repo/docs/notes"; echo x > "$repo/docs/notes/a.md"
    git -C "$repo" add docs/notes/a.md; git -C "$repo" commit -qm side; git -C "$repo" checkout -q -
    echo m > "$repo/main.txt"; git -C "$repo" add main.txt; git -C "$repo" commit -qm main
    git -C "$repo" merge -q --no-ff -m merge side
    expect "a docs-only merge skips" 0 "READINESS-SKIPPED docs-only: docs/notes/a.md" readiness_main
    expect "a docs-only merge never starts the harness" 1 "" test -f "$repo/$READINESS_EXE_DIR/started"
    echo r > "$repo/docs/notes/repair.md"; git -C "$repo" add docs/notes/repair.md; git -C "$repo" commit -qm "docs repair"
    expect "a docs-only merge + docs repair skips" 0 "READINESS-SKIPPED docs-only:" readiness_main
    expect "a docs-only merge + docs repair never starts the harness" 1 "" test -f "$repo/$READINESS_EXE_DIR/started"
    git -C "$repo" config core.hooksPath "$repo/none"
    expect "no active pre-push hook: a docs-only join is red too" 1 "READINESS-FAIL PUSH-RANGE-INACTIVE" readiness_main
    git -C "$repo" config core.hooksPath "$READINESS_HOOKS"
  }
  merge_rows() {
    git -C "$repo" checkout -qb side; echo 'class B {}' > "$repo/src/B.cs"
    git -C "$repo" add src/B.cs; git -C "$repo" commit -qm side; git -C "$repo" checkout -q -
    git -C "$repo" merge -q --no-ff -m merge side
    mkdir -p "$repo/docs/notes"; echo r > "$repo/docs/notes/r.md"; git -C "$repo" add docs/notes/r.md; git -C "$repo" commit -qm "docs repair"
    touch -t 200001010000 "$repo/src/A.cs" "$repo/src/B.cs"
    printf '%s\n' 'PASS A' 'SPLIT-PARTS x' > "$repo/$READINESS_EXE_DIR/out.txt"
    rm -f "$repo/$READINESS_EXE_DIR/started"
    expect "a code merge + docs repair runs the ring" 0 "READINESS-WALL" readiness_main
    expect "a code merge + docs repair starts the harness" 0 "--harness --readiness" cat "$repo/$READINESS_EXE_DIR/started"
    # The hold of a join is a file of the primary checkout, here the scratch repo; the start comes from its worktree (V-01).
    git -C "$repo" worktree add -q --detach "$repo-track"
    mkdir -p "$repo-track/$READINESS_EXE_DIR" "$repo/.tmp-cfd"
    cp "$repo/$READINESS_EXE_DIR"/{CfdWorkbench.Desktop.Tests,out.txt} "$repo-track/$READINESS_EXE_DIR/"
    readiness_plant_beside "$repo-track"
    touch -t 200001010000 "$repo-track/src/A.cs" "$repo-track/src/B.cs"
    READINESS_ROOT="$repo-track"
    expect "no hold: the ring in a worktree runs" 0 "READINESS-WALL" readiness_main
    rm -f "$repo-track/$READINESS_EXE_DIR/started"; echo join > "$repo/.tmp-cfd/JOIN-HOLD"
    expect "a hold of the primary: the ring in a worktree is refused" 1 "RUN-REFUSED join-hold: " readiness_main
    expect "a ring that a hold refuses never starts the harness" 1 "" test -f "$repo-track/$READINESS_EXE_DIR/started"
    export CFDW_JOIN_RUN=1
    expect "a hold and an inherited variable: the ring in a worktree is refused" 1 "RUN-REFUSED join-hold: " readiness_main
    READINESS_ROOT="$repo"
    expect "a hold: the join's own ring runs" 0 "READINESS-WALL" readiness_main
    unset CFDW_JOIN_RUN
    expect "a hold: a ring that nobody authorized is refused in the primary too" 1 "RUN-REFUSED join-hold: " readiness_main
  }
  # The groups run beside each other, each in its own scratch repo. A group that does not run all its rows is a red.
  group() {  # the function that holds the rows
    ( repo="$dir/$1"; READINESS_ROOT="$repo"; total=0; fails=0; make_repo "$repo"; "$1"; echo "GROUP-END $total $fails" ) > "$dir/$1.out" 2>&1 &
  }
  plan="run_rows:11 docs_rows:5 merge_rows:8 harness_rows:6 build_rows:5"
  for name in $plan; do group "${name%:*}"; done
  wait
  for name in $plan; do
    wanted="${name#*:}"; name="${name%:*}"
    grep -v '^GROUP-END ' "$dir/$name.out"
    ran=$(sed -n 's/^GROUP-END \([0-9]*\) .*/\1/p' "$dir/$name.out"); fails=$((fails + $(grep -c '^SELFTEST FAIL ' "$dir/$name.out")))
    if [ "${ran:-0}" -ne "$wanted" ]; then echo "SELFTEST FAIL group $name: ${ran:-0} of $wanted rows ran"; fails=$((fails + 1)); fi
    # The two groups of the harnesses beside Desktop are not in the total below.
    case "$name" in harness_rows|build_rows) beside=$((beside + ${ran:-0}));; *) total=$((total + ${ran:-0}));; esac
  done
  expect "a self-test that fails says how to restore the index" 1 "$restore" env TMPDIR="$dir/absent" bash "${BASH_SOURCE[0]}" --self-test
  echo "SELFTEST $beside harness rows ran; the self-test took $((SECONDS - began)) s"
  READINESS_TIMEOUT_S="$saved_n"; READINESS_KNOWN_PIN="$saved_pin"

  rm -rf "$dir"
  if [ "$total" -ne 49 ]; then echo "SELFTEST FAIL $total of 49 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $total rows, $fails red"
  [ "$fails" -eq 0 ]
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  if [ "${1:-}" = "--self-test" ]; then join_ring_step readiness_self_test; exit $?; fi
  if [ "${1:-}" = "--kill-part" ]; then readiness_kill_part; exit $?; fi
  readiness_main; exit $?
fi
