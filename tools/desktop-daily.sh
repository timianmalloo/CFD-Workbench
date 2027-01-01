#!/usr/bin/env bash
# One whole Desktop harness on the laptop, on main, after the last join of each day that has one (Ruling 436): the hosted runs
# have no GPU for the windows and 100 % scale only.
#
#   tools/desktop-daily.sh              builds and runs it (Release of HEAD, about 7 minutes, alone) and records the result
#   tools/desktop-daily.sh --remind     says whether the last day with joins has its run; the join prints this, and it stops nothing
#   tools/desktop-daily.sh --self-test  scratch repositories (every join; a few seconds)
#
# The record: <primary>/.tmp-readiness/desktop-daily.tsv, one line a run: time, commit, exit, passed, failed. Not in git.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$here/join-ring.sh"

daily_build() {  # repo
  (cd "$1" && dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -nologo -v q)
}

daily_run() {  # repo
  local root="$1" primary head after dirty exe log rc=0 passed failed
  primary=$(join_ring_primary "$root") || { echo "DAILY-FAIL git cannot name the primary checkout"; return 1; }
  unset CFD_TEST_ONLY CFD_HOSTED_RUN CFD_TEST_CHILD_WRAPPER CFDW_JOIN_RUN
  join_ring_may_start "$root" || return 1
  head=$(git -C "$root" rev-parse --verify -q 'HEAD^{commit}' 2>/dev/null) || { echo "DAILY-FAIL git cannot name HEAD"; return 1; }
  dirty=$(git -C "$root" status --porcelain --untracked-files=normal -- \
    src tests DESIGN.md global.json 'Directory.*.props' 'Directory.*.targets' \
    ':(exclude)*/bin' ':(exclude)*/bin/*' ':(exclude)*/obj' ':(exclude)*/obj/*' 2>/dev/null) || {
    echo "DAILY-FAIL git cannot check working tree state"; return 1
  }
  if [ -n "$dirty" ]; then
    echo "DAILY-FAIL uncommitted build input ($(printf '%s\n' "$dirty" | head -1))"; return 1
  fi
  daily_build "$root" || { echo "DAILY-FAIL Release build of Desktop tests failed"; return 1; }
  exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests"
  [ -f "$exe.exe" ] && exe="$exe.exe"
  [ -f "$exe" ] || { echo "DAILY-FAIL no Release Desktop test exe"; return 1; }
  mkdir -p "$primary/.tmp-readiness"; log="$primary/.tmp-readiness/desktop-daily.log"
  export CFD_DESKTOP_SLOTS_BASELINE=$(( $(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2) / 2 ))
  (cd "$root" && "$exe" --harness) < /dev/null > "$log" 2>&1 || rc=$?
  after=$(git -C "$root" rev-parse --verify -q 'HEAD^{commit}' 2>/dev/null || true)
  if [ "$after" != "$head" ]; then
    echo "DAILY-FAIL HEAD moved during the run (${head:0:12} -> ${after:0:12}); nothing recorded"; return 1
  fi
  passed=$(grep -c '^PASS ' "$log" || true)
  failed=$(grep -c '^FAIL ' "$log" || true)
  if [ "$rc" -eq 0 ] && [ "$passed" -eq 0 ]; then
    echo "DAILY-FAIL Desktop harness exited 0 with zero PASS lines; nothing recorded"; return 1
  fi
  printf '%s\t%s\t%s\t%s\t%s\n' "$(date +%FT%T%z)" "$head" "$rc" "$passed" "$failed" \
    >> "$primary/.tmp-readiness/desktop-daily.tsv"
  tail -1 "$primary/.tmp-readiness/desktop-daily.tsv"
  grep '^FAIL ' "$log" | cut -c1-300 || true
  return "$rc"
}

# repo, today (YYYY-MM-DD). The last day before today with a join on main, and whether a green whole run holds its last join.
daily_remind() {
  local root="$1" today="$2" primary day last record commit rc passed failed
  primary=$(join_ring_primary "$root") || { echo "DAILY-DESKTOP unknown: git cannot name the primary checkout"; return 0; }
  record="$primary/.tmp-readiness/desktop-daily.tsv"
  read -r last day < <(git -C "$root" log --first-parent --grep='^chore(join):' --date=format-local:%Y-%m-%d --format='%H %cd' main 2>/dev/null |
    awk -v today="$today" '$2 < today { print; exit }')
  if [ -z "${last:-}" ]; then echo "DAILY-DESKTOP no join before $today"; return 0; fi
  if [ -f "$record" ]; then
    while IFS=$'\t' read -r _ commit rc passed failed; do
      if [ "$rc" = 0 ] && [ "$failed" = 0 ] && [ "${passed:-0}" -gt 0 ] 2>/dev/null &&
        git -C "$root" merge-base --is-ancestor "$last" "$commit" 2>/dev/null; then
        echo "DAILY-DESKTOP $day has its whole Desktop run on the laptop (${commit:0:12})"; return 0
      fi
    done < "$record"
  fi
  echo "DAILY-DESKTOP MISSING: $day had joins (the last is ${last:0:12}), and no green whole Desktop run on this machine holds them. Run tools/desktop-daily.sh"
}

daily_self_test() {
  join_ring_own_environment
  local dir repo fails=0 rows=0 out first head_now bin exe tsv rc before after tab=$'\t' build_log
  dir=$(mktemp -d "${TMPDIR:-/tmp}/desktop-daily.XXXXXX") || return 1; repo="$dir/repo"
  row() {  # label, wanted text
    out=$(daily_remind "$repo" 2030-01-03); rows=$((rows + 1))
    case "$out" in *"$2"*) echo "SELFTEST PASS $1";; *) echo "SELFTEST FAIL $1: wanted \"$2\", got $out"; fails=$((fails + 1));; esac
  }
  commit() { GIT_COMMITTER_DATE="$1T12:00:00" git -C "$repo" commit -q --allow-empty -m "$2"; }
  git init -q -b main "$repo"; git -C "$repo" config user.name t; git -C "$repo" config user.email t@example.invalid; git -C "$repo" config commit.gpgsign false; git -C "$repo" config core.autocrlf false
  commit 2030-01-01 base; row "no join yet" "no join before"
  commit 2030-01-02 "chore(join): one"; first=$(git -C "$repo" rev-parse HEAD); row "a day with a join and no run" "MISSING: 2030-01-02"
  mkdir -p "$repo/.tmp-readiness"; printf 't\t%s\t1\t9\t1\n' "$first" > "$repo/.tmp-readiness/desktop-daily.tsv"; row "a red run does not count" "MISSING"
  printf 't\t%s\t0\t0\t0\n' "$first" >> "$repo/.tmp-readiness/desktop-daily.tsv"; row "a zero-pass run does not count" "MISSING"
  printf 't\t%s\t0\t9\t0\n' "$first" >> "$repo/.tmp-readiness/desktop-daily.tsv"; row "a green run of the last join" "2030-01-02 has its whole Desktop run"
  commit 2030-01-02 "chore(join): two"; row "a later join of that day" "MISSING"
  commit 2030-01-03 "chore(join): today"; printf 't\t%s\t0\t9\t0\n' "$(git -C "$repo" rev-parse HEAD)" >> "$repo/.tmp-readiness/desktop-daily.tsv"
  row "a run that holds a later commit" "2030-01-02 has its whole Desktop run"

  # FR-367: daily_run builds Release from a clean tree, runs the exe, checks HEAD stayed put, and rejects zero PASS.
  mkdir -p "$repo/src" "$repo/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0" "$dir/bin"
  echo 'class A {}' > "$repo/src/A.cs"
  git -C "$repo" add src/A.cs; GIT_COMMITTER_DATE="2030-01-03T12:05:00" git -C "$repo" commit -q -m "add source"
  head_now=$(git -C "$repo" rev-parse HEAD)
  bin="$repo/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
  exe="$bin/CfdWorkbench.Desktop.Tests"
  tsv="$repo/.tmp-readiness/desktop-daily.tsv"
  build_log="$dir/build.log"
  printf '%s\n' '#!/usr/bin/env bash' 'echo "$*" > "$DAILY_BUILD_LOG"' '[ "${DAILY_BUILD_FAIL:-0}" -eq 0 ]' > "$dir/bin/dotnet"
  chmod +x "$dir/bin/dotnet"
  plant_exe() { printf '%s\n' '#!/usr/bin/env bash' 'touch "$(dirname "$0")/started"' "$@" > "$exe"; chmod +x "$exe"; }
  run_refused() {  # label, wanted text, expect_started (yes|no), expect_built (yes|no)
    local target="${TARGET_REPO:-$repo}" tbin ttsv started=no built=no
    tbin="$target/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
    ttsv="$target/.tmp-readiness/desktop-daily.tsv"
    rm -f "$tbin/started" "$build_log"; before=$([ -f "$ttsv" ] && wc -l < "$ttsv" || echo 0)
    out=$(PATH="$dir/bin:$PATH" DAILY_BUILD_LOG="$build_log" DAILY_BUILD_FAIL="${BUILD_FAIL:-0}" daily_run "$target" 2>&1); rc=$?
    after=$([ -f "$ttsv" ] && wc -l < "$ttsv" || echo 0); rows=$((rows + 1))
    [ -f "$tbin/started" ] && started=yes; [ -f "$build_log" ] && built=yes
    if [ "$rc" -ne 0 ] && [ "$before" -eq "$after" ] && [ "$started" = "$3" ] && [ "$built" = "$4" ] && printf '%s\n' "$out" | grep -qF -e "$2"; then
      echo "SELFTEST PASS $1"
    else
      echo "SELFTEST FAIL $1: rc=$rc lines $before->$after started=$started(want $3) built=$built(want $4) out=$(printf '%s' "$out" | tr '\n' ' ')"
      fails=$((fails + 1))
    fi
  }

  plant_exe 'echo "PASS A"'
  echo 'class A { int x; }' > "$repo/src/A.cs"
  run_refused "changed tree (modified) is red, never builds or starts, writes no record" "DAILY-FAIL uncommitted build input" no no
  git -C "$repo" checkout -q -- src/A.cs

  echo 'class B {}' > "$repo/src/B.cs"
  run_refused "changed tree (untracked) is red, never builds or starts, writes no record" "DAILY-FAIL uncommitted build input" no no
  rm -f "$repo/src/B.cs"

  local unborn="$dir/unborn"
  git init -q -b main "$unborn"
  mkdir -p "$unborn/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
  cp "$exe" "$unborn/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests"
  TARGET_REPO="$unborn" run_refused "unborn HEAD is red, never builds or starts, writes no record" "DAILY-FAIL git cannot name HEAD" no no

  mkdir -p "$repo/.tmp-cfd"; echo "runner-1 join-1 2030-01-03T12:00:00Z" > "$repo/.tmp-cfd/JOIN-HOLD"
  run_refused "JOIN-HOLD refuses build and run, writes no record" "RUN-REFUSED join-hold:" no no
  rm -f "$repo/.tmp-cfd/JOIN-HOLD"

  BUILD_FAIL=1 run_refused "failed build is red, never starts exe, writes no record" "DAILY-FAIL Release build" no yes

  plant_exe 'GIT_COMMITTER_DATE="2030-01-03T12:10:00" git commit -q --allow-empty -m "moved mid-run"' 'echo "PASS A"'
  run_refused "HEAD moved during the run is red and writes no record" "DAILY-FAIL HEAD moved during the run" yes yes
  git -C "$repo" reset -q --hard "$head_now"

  plant_exe 'exit 0'
  run_refused "zero PASS lines is red and writes no record" "zero PASS lines" yes yes

  rm -f "$tsv" "$build_log"
  plant_exe 'echo "PASS A"' 'echo "PASS B"'
  out=$(PATH="$dir/bin:$PATH" DAILY_BUILD_LOG="$build_log" daily_run "$repo" 2>&1); rc=$?; rows=$((rows + 1))
  if [ "$rc" -eq 0 ] &&
     grep -qF "build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release" "$build_log" 2>/dev/null &&
     grep -qE "^[^${tab}]+${tab}${head_now}${tab}0${tab}2${tab}0\$" "$tsv" 2>/dev/null; then
    echo "SELFTEST PASS a good run builds Release and records HEAD"
  else
    echo "SELFTEST FAIL a good run builds Release and records HEAD: rc=$rc build=$(cat "$build_log" 2>/dev/null) tsv=$(cat "$tsv" 2>/dev/null) out=$(printf '%s' "$out" | tr '\n' ' ')"
    fails=$((fails + 1))
  fi

  rm -rf "$dir"
  if [ "$rows" -ne 15 ]; then echo "SELFTEST FAIL $rows of 15 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $rows rows, $fails red"
  [ "$fails" -eq 0 ]
}

case "${1:-}" in
  --self-test) daily_self_test;;
  --remind) daily_remind "$(cd "$here/.." && pwd -P)" "$(date +%F)";;
  "") daily_run "$(cd "$here/.." && pwd -P)";;
  *) echo "usage: desktop-daily.sh [--remind|--self-test]"; exit 64;;
esac
