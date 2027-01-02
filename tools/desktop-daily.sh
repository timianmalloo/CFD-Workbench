#!/usr/bin/env bash
# One whole Desktop harness on the laptop, on main, after the last join of each day that has one (Ruling 436): the hosted runs
# have no GPU for the windows and 100 % scale only.
#
# After it, in the same worktree, each thing that a join takes from its hosted run (docs/coordination/join-hosted.json; Ruling 480),
# because the machine that showed it there is not this laptop.
#
#   tools/desktop-daily.sh              builds and runs Release of main in a detached worktree (~7 min and ~12 min, alone) and records it
#   tools/desktop-daily.sh --remind     says what the last day with joins has of it. The joins read the same records (tools/join_hosted.py):
#                                       without them a join takes nothing from a hosted run, and what was red must be green in the join
#   tools/desktop-daily.sh --self-test  scratch repositories (every join; a few seconds)
#
# It refuses to start while a join or a solve has the laptop, and while the laptop is loaded.
# The records, not in git: <primary>/.tmp-readiness/desktop-daily.tsv, one line a run: time, commit, exit, passed, failed; and
# join-hosted-daily.tsv beside it, one line for each thing: time, commit, command, exit, seconds.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$here/join-ring.sh"

daily_python() { bash "$here/ensure-python.sh" --check; }
daily_load() { "$(daily_python)" "$here/dispatch-gate.py" --running 0 | tail -1; }
daily_pause() { sleep 10; }
daily_hosted() { (cd "$1" && "$(daily_python)" tools/join_hosted.py --daily "$2"); }   # worktree, folder of the records

# primary. A daily run beside other work would judge the other work.
daily_quiet() {
  local busy load try
  for busy in JOIN-PENDING SOLVER-BUSY; do
    if [ -e "$1/.tmp-cfd/$busy" ]; then echo "DAILY-REFUSED $busy: $(head -1 "$1/.tmp-cfd/$busy" | cut -c1-120)"; return 1; fi
  done
  for try in 1 2 3 4 5 6; do
    load=$(daily_load)
    case "$load" in "GO "*) echo "DAILY-LOAD $load"; return 0;; esac
    [ "$try" -eq 6 ] || daily_pause
  done
  echo "DAILY-REFUSED the laptop is loaded, six looks: ${load:-no answer}"; return 1
}

daily_build() { (cd "$1" && dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q); }

daily_lock() {  # lock-dir, pid
  local lock="$1" pid="$2" owner
  if mkdir "$lock" 2>/dev/null; then printf '%s\n' "$pid" > "$lock/pid"; return 0; fi
  owner=$(cat "$lock/pid" 2>/dev/null || true)
  echo "DAILY-FAIL lock folder $lock stands (pid ${owner:-unknown}); remove the folder when no daily run is alive"; return 1
}

daily_cleanup() {
  local p="${DAILY_CLEAN_PRIMARY:-}" w="${DAILY_CLEAN_WT:-}" l="${DAILY_CLEAN_LOCK:-}" id="${DAILY_CLEAN_PID:-}"
  DAILY_CLEAN_PRIMARY="" DAILY_CLEAN_WT="" DAILY_CLEAN_LOCK="" DAILY_CLEAN_PID=""
  [ -n "$w" ] && [ -e "$w" ] && { git -C "$p" worktree remove --force "$w" >/dev/null 2>&1 || { rm -rf "$w"; git -C "$p" worktree prune >/dev/null 2>&1 || true; }; }
  [ -n "$l" ] && [ "$(cat "$l/pid" 2>/dev/null || true)" = "$id" ] && rm -rf "$l" || true
}

daily_run() {  # repo
  local root="$1" primary head pid lock wt exe log rc=0 passed failed
  primary=$(join_ring_primary "$root") || { echo "DAILY-FAIL git cannot name the primary checkout"; return 1; }
  unset CFD_TEST_ONLY CFD_HOSTED_RUN CFD_TEST_CHILD_WRAPPER CFDW_JOIN_RUN
  join_ring_may_start "$root" || return 1
  daily_quiet "$primary" || return 1
  head=$(git -C "$primary" rev-parse --verify -q 'refs/heads/main^{commit}' 2>/dev/null) || { echo "DAILY-FAIL git cannot name HEAD of main"; return 1; }
  mkdir -p "$primary/.tmp-readiness"
  pid="${BASHPID:-$$}"; lock="$primary/.tmp-readiness/desktop-daily.lock"; wt="$primary/.tmp-readiness/daily-${head:0:12}-$pid"
  daily_lock "$lock" "$pid" || return 1
  DAILY_CLEAN_PRIMARY="$primary" DAILY_CLEAN_WT="" DAILY_CLEAN_LOCK="$lock" DAILY_CLEAN_PID="$pid"
  trap daily_cleanup EXIT RETURN; trap 'daily_cleanup; exit 130' INT; trap 'daily_cleanup; exit 143' TERM
  git -C "$primary" worktree add -q --detach "$wt" "$head" || { echo "DAILY-FAIL git could not create worktree for ${head:0:12}"; return 1; }
  DAILY_CLEAN_WT="$wt"
  daily_build "$wt" || { echo "DAILY-FAIL Release build of Desktop tests failed"; return 1; }
  exe="$wt/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests"
  [ -f "$exe.exe" ] && exe="$exe.exe"
  [ -f "$exe" ] || { echo "DAILY-FAIL no Release Desktop test exe"; return 1; }
  log="$primary/.tmp-readiness/desktop-daily.log"
  export CFD_DESKTOP_SLOTS_BASELINE=$(( $(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2) / 2 ))
  (cd "$wt" && "$exe" --harness) < /dev/null > "$log" 2>&1 || rc=$?
  passed=$(grep -c '^PASS ' "$log" || true); failed=$(grep -c '^FAIL ' "$log" || true)
  if [ "$rc" -eq 0 ] && [ "$passed" -eq 0 ]; then echo "DAILY-FAIL Desktop harness exited 0 with zero PASS lines; nothing recorded"; return 1; fi
  printf '%s\t%s\t%s\t%s\t%s\n' "$(date +%FT%T%z)" "$head" "$rc" "$passed" "$failed" >> "$primary/.tmp-readiness/desktop-daily.tsv"
  tail -1 "$primary/.tmp-readiness/desktop-daily.tsv"; grep '^FAIL ' "$log" | cut -c1-300 || true
  [ "$failed" -eq 0 ] || [ "$rc" -ne 0 ] || rc=1
  daily_hosted "$wt" "$primary/.tmp-readiness" || rc=1
  return "$rc"
}

# repo, today (YYYY-MM-DD). One reader of the records for the reminder and for the join: tools/join_hosted.py.
daily_remind() { "$(daily_python)" "$here/join_hosted.py" --remind "$@"; }

daily_self_test() {
  join_ring_own_environment
  local busy dir repo fails=0 rows=0 out first head_now tsv rc before after tab=$'\t' build_log stub_exe started_file lock
  dir=$(mktemp -d "${TMPDIR:-/tmp}/desktop-daily.XXXXXX") || return 1; repo="$dir/repo"; tsv="$repo/.tmp-readiness/desktop-daily.tsv"
  check() { rows=$((rows + 1)); if [ "$2" -eq 0 ]; then echo "SELFTEST PASS $1"; else echo "SELFTEST FAIL $1: $3"; fails=$((fails + 1)); fi; }
  row() { out=$(daily_remind "$repo" 2030-01-03); case "$out" in *"$2"*) check "$1" 0 "";; *) check "$1" 1 "wanted \"$2\", got $out";; esac; }
  commit() { GIT_COMMITTER_DATE="$1T12:00:00" git -C "$repo" commit -q --allow-empty -m "$2"; }
  git init -q -b main "$repo"; git -C "$repo" config user.name t; git -C "$repo" config user.email t@example.invalid; git -C "$repo" config commit.gpgsign false; git -C "$repo" config core.autocrlf false
  commit 2030-01-01 base; row "no join yet" "no join before"
  commit 2030-01-02 "chore(join): one"; first=$(git -C "$repo" rev-parse HEAD); row "a day with a join and no run" "MISSING: 2030-01-02"
  mkdir -p "$repo/.tmp-readiness"; printf 't\t%s\t1\t9\t1\n' "$first" > "$tsv"; row "a red run is red" "DAILY-DESKTOP RED"
  printf 't\t%s\t0\t0\t0\n' "$first" >> "$tsv"; row "a zero-pass run is red" "DAILY-DESKTOP RED"
  printf 't\t%s\t0\t9\t0\n' "$first" >> "$tsv"; row "a green run of the last join" "2030-01-02 has its whole Desktop run"
  commit 2030-01-02 "chore(join): two"; row "a later join of that day" "MISSING"
  commit 2030-01-03 "chore(join): today"; printf 't\t%s\t0\t9\t0\n' "$(git -C "$repo" rev-parse HEAD)" >> "$tsv"
  row "a run that holds a later commit" "2030-01-02 has its whole Desktop run"

  # The machine and the second half are stubs here; the rows below change them.
  daily_load() { echo "${LOAD:-GO load=1}"; }; daily_pause() { :; }
  daily_hosted() { echo "$1 $2" > "$dir/hosted-ran"; return "${HOSTED_RC:-0}"; }
  # FR-367: detached worktree build/run of main, lock folder, cleanup on pass and failure.
  mkdir -p "$repo/src" "$dir/bin"; echo 'class A {}' > "$repo/src/A.cs"
  git -C "$repo" add src/A.cs; GIT_COMMITTER_DATE="2030-01-03T12:05:00" git -C "$repo" commit -q -m "add source"
  head_now=$(git -C "$repo" rev-parse HEAD); build_log="$dir/build.log"; stub_exe="$dir/stub-exe"; started_file="$dir/started"; lock="$repo/.tmp-readiness/desktop-daily.lock"
  printf '%s\n' '#!/usr/bin/env bash' 'printf "%s\t%s\n" "$PWD" "$*" > "$DAILY_BUILD_LOG"' '[ "${DAILY_BUILD_FAIL:-0}" -eq 0 ] || exit 1' \
    'mkdir -p tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0' 'cp "$DAILY_STUB_EXE" tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests' > "$dir/bin/dotnet"
  chmod +x "$dir/bin/dotnet"
  plant_exe() { printf '%s\n' '#!/usr/bin/env bash' 'echo "$PWD" > "$DAILY_STARTED"' "$@" > "$stub_exe"; chmod +x "$stub_exe"; }
  no_leftovers() { [ ! -e "$1/.tmp-readiness/desktop-daily.lock" ] && [ -z "$(ls -d "$1/.tmp-readiness/daily-"* 2>/dev/null)" ]; }
  tsv_has() { grep -qE "^[^${tab}]+${tab}${head_now}${tab}0${tab}$1${tab}0\$" "$tsv"; }
  call_daily() { PATH="$dir/bin:$PATH" DAILY_BUILD_LOG="${2:-$build_log}" DAILY_BUILD_FAIL="${BUILD_FAIL:-0}" DAILY_STUB_EXE="$stub_exe" DAILY_STARTED="${3:-$started_file}" DAILY_PRIMARY="$repo" daily_run "$1"; }
  run_refused() {  # label, wanted text, expect_started (yes|no), expect_built (yes|no)
    local target="${TARGET_REPO:-$repo}" ttsv started=no built=no
    ttsv="$target/.tmp-readiness/desktop-daily.tsv"; rm -f "$started_file" "$build_log"
    before=$([ -f "$ttsv" ] && wc -l < "$ttsv" || echo 0); out=$(call_daily "$target" 2>&1); rc=$?
    after=$([ -f "$ttsv" ] && wc -l < "$ttsv" || echo 0)
    [ -f "$started_file" ] && started=yes; [ -f "$build_log" ] && built=yes
    [ "$rc" -ne 0 ] && [ "$before" -eq "$after" ] && [ "$started" = "$3" ] && [ "$built" = "$4" ] && no_leftovers "$target" &&
      ([ "$4" = no ] || grep -qF "daily-${head_now:0:12}-" "$build_log") && printf '%s\n' "$out" | grep -qF -e "$2"
    check "$1" $? "rc=$rc lines $before->$after started=$started(want $3) built=$built(want $4) out=$(printf '%s' "$out" | tr '\n' ' ')"
  }
  plant_exe 'echo "PASS A"'
  local unborn="$dir/unborn"; git init -q -b main "$unborn"
  TARGET_REPO="$unborn" run_refused "unborn main is red, never builds or starts, writes no record" "DAILY-FAIL git cannot name" no no
  mkdir -p "$repo/.tmp-cfd"; echo "runner-1 join-1 2030-01-03T12:00:00Z" > "$repo/.tmp-cfd/JOIN-HOLD"
  run_refused "JOIN-HOLD refuses build and run, writes no record" "RUN-REFUSED join-hold:" no no; rm -f "$repo/.tmp-cfd/JOIN-HOLD"
  BUILD_FAIL=1 run_refused "failed build is red, never starts exe, writes no record, removes worktree" "DAILY-FAIL Release build" no yes
  LOAD="WAIT load=9" run_refused "a loaded laptop: no build, no run, no record" "DAILY-REFUSED the laptop is loaded" no no
  for busy in JOIN-PENDING SOLVER-BUSY; do
    echo "someone" > "$repo/.tmp-cfd/$busy"; run_refused "$busy refuses the daily run" "DAILY-REFUSED $busy: someone" no no; rm -f "$repo/.tmp-cfd/$busy"
  done
  plant_exe 'exit 0'; run_refused "zero PASS lines is red, writes no record, removes worktree" "zero PASS lines" yes yes

  rm -f "$tsv" "$build_log" "$started_file"; plant_exe 'echo "PASS A"' 'echo "PASS B"'; out=$(call_daily "$repo" 2>&1); rc=$?
  [ "$rc" -eq 0 ] && [ ! -e "$repo/tests/CfdWorkbench.Desktop.Tests/bin" ] && no_leftovers "$repo" && tsv_has 2 &&
    grep -qF "daily-${head_now:0:12}-" "$build_log" && grep -qF "build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release" "$build_log" &&
    grep -qF "daily-${head_now:0:12}-" "$started_file"
  check "a good run builds and runs in a detached worktree, records main HEAD, and removes it" $? "rc=$rc build=$(cat "$build_log" 2>/dev/null) tsv=$(cat "$tsv" 2>/dev/null) out=$(printf '%s' "$out" | tr '\n' ' ')"

  grep -q "/daily-${head_now:0:12}-[0-9]* .*/.tmp-readiness$" "$dir/hosted-ran"
  check "the things of the hosted run follow in the same worktree" $? "$(cat "$dir/hosted-ran" 2>/dev/null)"
  HOSTED_RC=1 call_daily "$repo" > /dev/null 2>&1; rc=$?; check "a red one of them makes the daily run red" $((rc == 1 ? 0 : 1)) "rc=$rc"
  rm -f "$dir/hosted-ran"; plant_exe 'echo "PASS A"' 'echo "FAIL B x"' 'exit 1'; call_daily "$repo" > /dev/null 2>&1; rc=$?
  [ "$rc" -eq 1 ] && [ -f "$dir/hosted-ran" ] && tail -1 "$tsv" | grep -q "${tab}1${tab}1${tab}1$"
  check "a red Desktop run is recorded, and they follow all the same" $? "rc=$rc tsv=$(tail -1 "$tsv")"

  rm -f "$tsv" "$build_log" "$started_file"; echo 'class A { int dirty; }' > "$repo/src/A.cs"
  plant_exe 'echo "class A { int mid; }" > "$DAILY_PRIMARY/src/A.cs"' \
    'GIT_COMMITTER_DATE="2030-01-03T12:10:00" git -C "$DAILY_PRIMARY" commit -q --allow-empty -m "moved mid-run"' 'echo "PASS A"'
  out=$(call_daily "$repo" 2>&1); rc=$?
  [ "$rc" -eq 0 ] && no_leftovers "$repo" && tsv_has 1
  check "an edit in the primary during the run does not change what is recorded" $? "rc=$rc tsv=$(cat "$tsv" 2>/dev/null) out=$(printf '%s' "$out" | tr '\n' ' ')"
  git -C "$repo" reset -q --hard "$head_now"

  local hold_ready="$dir/hold-ready" hold_go="$dir/hold-go" p1 rc1 out2 rc2 i
  rm -f "$tsv" "$hold_ready" "$hold_go" "$dir/build2.log" "$dir/started2"
  plant_exe 'if [ -n "${DAILY_WAIT:-}" ]; then touch "$DAILY_READY"; while [ ! -f "$DAILY_WAIT" ]; do sleep 0.05; done; fi' 'echo "PASS A"'
  DAILY_READY="$hold_ready" DAILY_WAIT="$hold_go" call_daily "$repo" "$build_log" "$started_file" >"$dir/p1.out" 2>&1 &
  p1=$!; i=0; while [ ! -f "$hold_ready" ] && [ "$i" -lt 100 ]; do sleep 0.05; i=$((i + 1)); done
  out2=$(call_daily "$repo" "$dir/build2.log" "$dir/started2" 2>&1); rc2=$?; touch "$hold_go"; wait "$p1"; rc1=$?
  [ "$rc2" -ne 0 ] && [ "$rc1" -eq 0 ] && [ ! -f "$dir/build2.log" ] && [ ! -f "$dir/started2" ] && no_leftovers "$repo" &&
    printf '%s\n' "$out2" | grep -qF "DAILY-FAIL lock folder $lock stands (pid $p1)" &&
    printf '%s\n' "$out2" | grep -qF "remove the folder when no daily run is alive"
  check "a second daily run while one is live is refused in words" $? "rc1=$rc1 rc2=$rc2 out2=$(printf '%s' "$out2" | tr '\n' ' ')"

  local dead; ( : ) & dead=$!; wait "$dead"
  rm -f "$tsv" "$build_log" "$started_file"; mkdir -p "$lock"; echo "$dead" > "$lock/pid"
  plant_exe 'echo "PASS A"'; out=$(call_daily "$repo" 2>&1); rc=$?
  [ "$rc" -ne 0 ] && [ ! -f "$build_log" ] && [ ! -f "$started_file" ] && [ ! -f "$tsv" ] && [ -d "$lock" ] &&
    printf '%s\n' "$out" | grep -qF "DAILY-FAIL lock folder $lock stands (pid $dead)" &&
    printf '%s\n' "$out" | grep -qF "remove the folder when no daily run is alive"
  check "a lock left by a dead process is refused in words" $? "rc=$rc out=$(printf '%s' "$out" | tr '\n' ' ')"
  rm -rf "$lock"

  local occ
  rm -f "$tsv" "$build_log" "$started_file" "$dir/occ-path"
  out=$(occ="$repo/.tmp-readiness/daily-${head_now:0:12}-${BASHPID:-$$}"; echo "$occ" > "$dir/occ-path"; mkdir -p "$occ"; echo keep > "$occ/keep"; call_daily "$repo" 2>&1); rc=$?
  occ=$(cat "$dir/occ-path")
  [ "$rc" -ne 0 ] && [ ! -f "$build_log" ] && [ ! -f "$started_file" ] && [ ! -f "$tsv" ] && [ ! -e "$lock" ] &&
    [ -f "$occ/keep" ] && [ "$(cat "$occ/keep")" = keep ] && printf '%s\n' "$out" | grep -qF "DAILY-FAIL git could not create worktree"
  check "an occupied worktree path is refused and keeps its content" $? "rc=$rc keep=$(cat "$occ/keep" 2>/dev/null || echo GONE) out=$(printf '%s' "$out" | tr '\n' ' ')"
  rm -rf "$occ"

  local broken="$dir/broken" blob
  cp -r "$repo" "$broken"; rm -rf "$broken/.tmp-readiness"
  blob=$(git -C "$broken" rev-parse HEAD:src/A.cs); rm -f "$broken/.git/objects/${blob:0:2}/${blob:2}"
  TARGET_REPO="$broken" run_refused "failed git worktree add leaves no half-made folder" "DAILY-FAIL git could not create worktree" no no

  rm -rf "$dir"
  if [ "$rows" -ne 23 ]; then echo "SELFTEST FAIL $rows of 23 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $rows rows, $fails red"
  [ "$fails" -eq 0 ]
}

case "${1:-}" in
  --self-test) daily_self_test;;
  --remind) daily_remind "$(cd "$here/.." && pwd -P)" "$(date +%F)";;
  "") daily_run "$(cd "$here/.." && pwd -P)";;
  *) echo "usage: desktop-daily.sh [--remind|--self-test]"; exit 64;;
esac
