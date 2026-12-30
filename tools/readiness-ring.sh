#!/usr/bin/env bash
# The join's readiness-ring step (docs/coordination/join.json checks, after tools/join-ring.sh). Ruling 297: on every join
# that is not docs-only (Ruling 89's rule, join_ring_decide), run the Desktop readiness tier in Release and fail the join on
# a readiness FAIL whose exact check name is not in tests/readiness-known-failures.txt. READINESS-MISS and SKIP lines are
# reported, never failing (Ruling 81). tools/run-tests.sh never spawns this ring (m12b-points 12.3); the join's test ring
# builds the exe first, and an exe older than HEAD's build inputs fails here instead of running stale code. A harness
# still running after READINESS_TIMEOUT_S is killed with its process tree and fails the join, whatever its log says.
# While a join holds the machine, only the join's own ring runs (join_ring_may_start): this one builds nothing, but it
# starts the harness.
#
#   tools/readiness-ring.sh              run, or skip, the ring for the current HEAD
#   tools/readiness-ring.sh --self-test  planted logs, a stubbed harness and scratch repos (every join and push; 76 s
#                                        beside other work on the Windows laptop, most of it git process starts)
#
# Log: $READINESS_LOG_DIR/readiness.log, default <repo>/.tmp-readiness/ (git-ignored; outside .tmp-tests, which
# run-tests.sh deletes). Bash 3.2-safe. Exit 0 when the ring passes or skips, else 1.

READINESS_HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$READINESS_HERE/join-ring.sh"

# The known-failures file's entry count. Changing the file changes this pin in the same reviewed diff (Ruling 297: the
# file only shrinks, except by an owner ruling).
READINESS_KNOWN_PIN=0
READINESS_EXE_DIR="tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
# The harness's wall-clock limit: about 3x the measured ring walls of 130-135 s (docs/proof/track-v-join-hardening). It
# is assigned here, never read from the environment, so no inherited variable changes it on a real join.
READINESS_TIMEOUT_S=420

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

# log, harness exit status, known-file. Prints the MISS, SKIP, FAIL and LISTED-STALE lines and one summary line.
readiness_verdict() {
  local log="$1" status="$2" known="$3" bad=0 names pass fails name line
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
  while IFS= read -r name; do
    [ -n "$name" ] || continue
    if awk -v n="$name" '$1 == "PASS" && $2 == n { found = 1 } END { exit !found }' "$log"; then
      echo "LISTED-STALE $name passed"
    elif ! awk -v n="$name" '($1 == "FAIL" || $1 == "SKIP" || $1 == "READINESS-MISS") && $2 == n { found = 1 } END { exit !found }' "$log"; then
      echo "LISTED-STALE $name did not appear"
    fi
  done <<< "$names"
  if ! grep -q '^SPLIT-PARTS ' "$log"; then echo "READINESS-FAIL the log has no end marker (SPLIT-PARTS): the harness did not finish"; bad=1; fi
  if [ "$pass" -eq 0 ]; then echo "READINESS-FAIL the log has zero PASS lines"; bad=1; fi
  if [ "$status" -ne 0 ] && [ "$fails" -eq 0 ]; then echo "READINESS-FAIL the harness exited $status with no FAIL line"; bad=1; fi
  echo "READINESS-COUNTS pass=$pass fail=$fails miss=$(grep -c '^READINESS-MISS ' "$log" || true) skip=$(grep -c '^SKIP ' "$log" || true) exit=$status"
  return "$bad"
}

# root, exe. Prints the first build input under the Desktop test's project graph that is newer than the newest build
# output beside the exe; prints nothing when the build is current. Every file but *.md counts as an input, so an unknown
# input type can only fail the ring, never let a stale exe run.
readiness_stale_input() {
  local root="$1" exe="$2" newest
  newest=$(ls -t "$exe" "$(dirname "$exe")"/*.dll 2>/dev/null | head -1)
  (cd "$root" && find src tests/CfdWorkbench.Desktop.Tests tests/HarnessTests.cs tests/Directory.Build.props \
      global.json Directory.Build.props Directory.Packages.props \
      \( -name bin -o -name obj \) -prune -o -type f ! -name '*.md' -newer "$newest" -print 2>/dev/null | head -1)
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

readiness_main() {
  local root verdict
  root="${READINESS_ROOT:-$(cd "$READINESS_HERE/.." && pwd -P)}"
  verdict=$(join_ring_decide "$root")
  case "$verdict" in
    skip*) echo "READINESS-SKIPPED docs-only: ${verdict#skip }"; return 0;;
  esac
  if ! join_ring_may_start "$root" || ! readiness_run "$root"; then join_ring_recovery; return 1; fi
}

readiness_run() {  # repo
  local root="$1" exe known log status start stale
  known="$root/tests/readiness-known-failures.txt"
  readiness_known_check "$known" "$root" "$READINESS_KNOWN_PIN" || return 1
  exe="$root/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests.exe"
  [ -f "$exe" ] || exe="$root/$READINESS_EXE_DIR/CfdWorkbench.Desktop.Tests"
  if [ ! -f "$exe" ]; then echo "READINESS-FAIL no Release Desktop test exe under $READINESS_EXE_DIR (the join's test ring builds it)"; return 1; fi
  stale=$(readiness_stale_input "$root" "$exe")
  if [ -n "$stale" ]; then echo "READINESS-FAIL the Desktop test exe is older than HEAD's build input $stale"; return 1; fi
  mkdir -p "${READINESS_LOG_DIR:-$root/.tmp-readiness}"
  log="${READINESS_LOG_DIR:-$root/.tmp-readiness}/readiness.log"
  rm -f "$log"
  # The same selector and probe variables run-tests.sh clears, so an inherited shell cannot narrow the ring.
  unset CFD_TEST_ONLY CFD_NATIVE_CAPABILITY_PROBE CFD_DESKTOP_SLOTS_BASELINE CFD_TEST_CHILD_WRAPPER \
        CFD_FORCE_HEAP_CORRUPTION CFD_COMPARE_ENCODE_TIMING CFD_SF2_TIMING CFD_VERTICES_GC_PROBE CFDW_JOIN_RUN
  start=$SECONDS
  readiness_run_bounded "$READINESS_TIMEOUT_S" "$log" "$root" "$exe" --harness --readiness
  status=$?
  echo "READINESS-WALL $((SECONDS - start)) s, log $log"
  if [ "$READINESS_TIMED_OUT" -eq 1 ]; then
    # D2: a timeout fails the join whatever the log says.
    echo "READINESS-FAIL timeout after $READINESS_TIMEOUT_S s: the harness and its child processes were killed"; return 1
  fi
  readiness_verdict "$log" "$status" "$known"
}

readiness_self_test() {
  local dir fails=0 total=0 out rc known rulings r gc saved_n saved_pin restore="RECOVERY 2: when docs/docs-index.js is the one modified file"
  unset CFDW_JOIN_RUN   # the join has it set, and the rows set it themselves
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
  expect "a listed check that passed prints LISTED-STALE" 0 "LISTED-STALE Readiness_Listed passed" readiness_verdict "$dir/log" 0 "$known"
  plant 'PASS A' 'SPLIT-PARTS x'
  expect "a listed check that did not appear prints LISTED-STALE" 0 "LISTED-STALE Readiness_Listed did not appear" readiness_verdict "$dir/log" 0 "$known"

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
  make_repo() {  # <repo>: one commit with the files the step reads; the stub exe is written after the inputs
    mkdir -p "$1/src" "$1/docs/notes" "$1/tests" "$1/$READINESS_EXE_DIR"
    git init -q "$1"; git -C "$1" config user.email t@t; git -C "$1" config user.name t; git -C "$1" config commit.gpgsign false
    git -C "$1" config core.autocrlf false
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
    printf '%s\n' 'PASS A' 'READINESS-MISS Readiness_Orbit load=not-recorded' 'SPLIT-PARTS x' > "$1/$READINESS_EXE_DIR/out.txt"
  }
  # N is a constant on a real join: an inherited variable of the same name does not change it (D3).
  expect "an inherited READINESS_TIMEOUT_S does not change N (420 s)" 0 "N=420" \
    env READINESS_TIMEOUT_S=5 bash -c '. "$1"; echo "N=$READINESS_TIMEOUT_S"' sourced "${BASH_SOURCE[0]}"
  saved_n="$READINESS_TIMEOUT_S"; saved_pin="$READINESS_KNOWN_PIN"
  READINESS_TIMEOUT_S=3; READINESS_KNOWN_PIN=1
  make_repo "$dir/run"
  READINESS_ROOT="$dir/run"
  expect "a current exe runs the ring and passes" 0 "READINESS-WALL" readiness_main
  expect "the stub was started with --harness --readiness" 0 "--harness --readiness" cat "$dir/run/$READINESS_EXE_DIR/started"
  expect "the ring log is kept under .tmp-readiness" 0 "SPLIT-PARTS" cat "$dir/run/.tmp-readiness/readiness.log"
  # A hung harness (D1, D2): its log passes on its own, yet the timeout fails the join and kills the process tree.
  printf '%s\n' 'PASS A' 'FAIL Readiness_Listed E: x' 'SPLIT-PARTS x' > "$dir/run/$READINESS_EXE_DIR/out.txt"
  touch "$dir/run/$READINESS_EXE_DIR/hang"
  expect "a hung harness fails the join with the timeout line" 1 "READINESS-FAIL timeout after 3 s" readiness_main
  expect "the hung harness's log alone would pass" 0 "READINESS-LISTED-FAIL Readiness_Listed" \
    readiness_verdict "$dir/run/.tmp-readiness/readiness.log" 0 "$dir/run/tests/readiness-known-failures.txt"
  expect "the hung harness started its grandchild" 0 "" test -s "$dir/run/$READINESS_EXE_DIR/grandchild"
  gc=$(cat "$dir/run/$READINESS_EXE_DIR/grandchild" 2>/dev/null)
  expect "the timeout leaves the grandchild dead" 1 "" kill -0 "$gc"
  kill "$gc" 2>/dev/null   # alive only under a mutant; never leak it into the CI job
  rm -f "$dir/run/$READINESS_EXE_DIR/hang"
  rm -f "$dir/run/$READINESS_EXE_DIR/started"; touch -t 203001010000 "$dir/run/src/A.cs"
  expect "a test exe older than HEAD's build fails" 1 "older than HEAD's build input src/A.cs" readiness_main
  expect "a stale exe is never started" 1 "" test -f "$dir/run/$READINESS_EXE_DIR/started"
  expect "a red step says how to restore the index" 1 "$restore" readiness_main
  make_repo "$dir/docs"
  git -C "$dir/docs" checkout -qb side; mkdir -p "$dir/docs/docs/notes"; echo x > "$dir/docs/docs/notes/a.md"
  git -C "$dir/docs" add docs/notes/a.md; git -C "$dir/docs" commit -qm side; git -C "$dir/docs" checkout -q -
  echo m > "$dir/docs/main.txt"; git -C "$dir/docs" add main.txt; git -C "$dir/docs" commit -qm main
  git -C "$dir/docs" merge -q --no-ff -m merge side
  READINESS_ROOT="$dir/docs"
  expect "a docs-only merge skips" 0 "READINESS-SKIPPED docs-only: docs/notes/a.md" readiness_main
  expect "a docs-only merge never starts the harness" 1 "" test -f "$dir/docs/$READINESS_EXE_DIR/started"
  echo r > "$dir/docs/docs/notes/repair.md"; git -C "$dir/docs" add docs/notes/repair.md; git -C "$dir/docs" commit -qm "docs repair"
  expect "a docs-only merge + docs repair skips" 0 "READINESS-SKIPPED docs-only:" readiness_main
  expect "a docs-only merge + docs repair never starts the harness" 1 "" test -f "$dir/docs/$READINESS_EXE_DIR/started"
  git -C "$dir/run" checkout -qb side; echo 'class B {}' > "$dir/run/src/B.cs"
  git -C "$dir/run" add src/B.cs; git -C "$dir/run" commit -qm side; git -C "$dir/run" checkout -q -
  git -C "$dir/run" merge -q --no-ff -m merge side
  mkdir -p "$dir/run/docs/notes"; echo r > "$dir/run/docs/notes/r.md"; git -C "$dir/run" add docs/notes/r.md; git -C "$dir/run" commit -qm "docs repair"
  touch -t 200001010000 "$dir/run/src/A.cs" "$dir/run/src/B.cs"
  printf '%s\n' 'PASS A' 'SPLIT-PARTS x' > "$dir/run/$READINESS_EXE_DIR/out.txt"
  rm -f "$dir/run/$READINESS_EXE_DIR/started"
  READINESS_ROOT="$dir/run"
  expect "a code merge + docs repair runs the ring" 0 "READINESS-WALL" readiness_main
  expect "a code merge + docs repair starts the harness" 0 "--harness --readiness" cat "$dir/run/$READINESS_EXE_DIR/started"
  # The hold of a join is a file of the primary checkout, here the scratch repo; the start comes from its worktree (V-01).
  git -C "$dir/run" worktree add -q --detach "$dir/track"
  mkdir -p "$dir/track/$READINESS_EXE_DIR" "$dir/run/.tmp-cfd"
  cp "$dir/run/$READINESS_EXE_DIR"/{CfdWorkbench.Desktop.Tests,out.txt} "$dir/track/$READINESS_EXE_DIR/"
  touch -t 200001010000 "$dir/track/src/A.cs" "$dir/track/src/B.cs"
  READINESS_ROOT="$dir/track"
  expect "no hold: the ring in a worktree runs" 0 "READINESS-WALL" readiness_main
  rm -f "$dir/track/$READINESS_EXE_DIR/started"; echo join > "$dir/run/.tmp-cfd/JOIN-HOLD"
  expect "a hold of the primary: the ring in a worktree is refused" 1 "RUN-REFUSED join-hold: " readiness_main
  expect "a ring that a hold refuses never starts the harness" 1 "" test -f "$dir/track/$READINESS_EXE_DIR/started"
  export CFDW_JOIN_RUN=1
  expect "a hold and an inherited variable: the ring in a worktree is refused" 1 "RUN-REFUSED join-hold: " readiness_main
  READINESS_ROOT="$dir/run"
  expect "a hold: the join's own ring runs" 0 "READINESS-WALL" readiness_main
  unset CFDW_JOIN_RUN
  expect "a hold: a ring that nobody authorized is refused in the primary too" 1 "RUN-REFUSED join-hold: " readiness_main
  expect "a self-test that fails says how to restore the index" 1 "$restore" env TMPDIR="$dir/absent" bash "${BASH_SOURCE[0]}" --self-test
  unset READINESS_ROOT
  READINESS_TIMEOUT_S="$saved_n"; READINESS_KNOWN_PIN="$saved_pin"

  rm -rf "$dir"
  if [ "$total" -ne 44 ]; then echo "SELFTEST FAIL $total of 44 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $total rows, $fails red"
  [ "$fails" -eq 0 ]
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  if [ "${1:-}" = "--self-test" ]; then join_ring_step readiness_self_test; exit $?; fi
  readiness_main; exit $?
fi
