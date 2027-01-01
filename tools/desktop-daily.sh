#!/usr/bin/env bash
# One whole Desktop harness on the laptop, on main, after the last join of each day that has one (Ruling 436): the hosted runs
# have no GPU for the windows and 100 % scale only.
#
#   tools/desktop-daily.sh              runs it (needs a Release build of HEAD, about 7 minutes, alone) and records the result
#   tools/desktop-daily.sh --remind     says whether the last day with joins has its run; the join prints this, and it stops nothing
#   tools/desktop-daily.sh --self-test  scratch repositories (every join; a few seconds)
#
# The record: <primary>/.tmp-readiness/desktop-daily.tsv, one line a run: time, commit, exit, passed, failed. Not in git.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
. "$here/join-ring.sh"

daily_run() {  # repo
  local root="$1" primary exe log rc=0
  primary=$(join_ring_primary "$root") || { echo "DAILY-FAIL git cannot name the primary checkout"; return 1; }
  exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests"
  [ -f "$exe.exe" ] && exe="$exe.exe"
  [ -f "$exe" ] || { echo "DAILY-FAIL no Release Desktop test exe"; return 1; }
  mkdir -p "$primary/.tmp-readiness"; log="$primary/.tmp-readiness/desktop-daily.log"
  unset CFD_TEST_ONLY CFD_HOSTED_RUN CFD_TEST_CHILD_WRAPPER CFDW_JOIN_RUN
  export CFD_DESKTOP_SLOTS_BASELINE=$(( $(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2) / 2 ))
  (cd "$root" && "$exe" --harness) < /dev/null > "$log" 2>&1 || rc=$?
  printf '%s\t%s\t%s\t%s\t%s\n' "$(date +%FT%T%z)" "$(git -C "$root" rev-parse HEAD)" "$rc" "$(grep -c '^PASS ' "$log")" "$(grep -c '^FAIL ' "$log")" \
    >> "$primary/.tmp-readiness/desktop-daily.tsv"
  tail -1 "$primary/.tmp-readiness/desktop-daily.tsv"
  grep '^FAIL ' "$log" | cut -c1-300
  return "$rc"
}

# repo, today (YYYY-MM-DD). The last day before today with a join on main, and whether a green whole run holds its last join.
daily_remind() {
  local root="$1" today="$2" primary day last record commit
  primary=$(join_ring_primary "$root") || { echo "DAILY-DESKTOP unknown: git cannot name the primary checkout"; return 0; }
  record="$primary/.tmp-readiness/desktop-daily.tsv"
  read -r last day < <(git -C "$root" log --first-parent --grep='^chore(join):' --date=format-local:%Y-%m-%d --format='%H %cd' main 2>/dev/null |
    awk -v today="$today" '$2 < today { print; exit }')
  if [ -z "${last:-}" ]; then echo "DAILY-DESKTOP no join before $today"; return 0; fi
  if [ -f "$record" ]; then
    while IFS=$'\t' read -r _ commit rc _ failed; do
      if [ "$rc" = 0 ] && [ "$failed" = 0 ] && git -C "$root" merge-base --is-ancestor "$last" "$commit" 2>/dev/null; then
        echo "DAILY-DESKTOP $day has its whole Desktop run on the laptop (${commit:0:12})"; return 0
      fi
    done < "$record"
  fi
  echo "DAILY-DESKTOP MISSING: $day had joins (the last is ${last:0:12}), and no green whole Desktop run on this machine holds them. Run tools/desktop-daily.sh"
}

daily_self_test() {
  join_ring_own_environment
  local dir repo fails=0 rows=0 out first
  dir=$(mktemp -d "${TMPDIR:-/tmp}/desktop-daily.XXXXXX") || return 1; repo="$dir/repo"
  row() {  # label, wanted text
    out=$(daily_remind "$repo" 2030-01-03); rows=$((rows + 1))
    case "$out" in *"$2"*) echo "SELFTEST PASS $1";; *) echo "SELFTEST FAIL $1: wanted \"$2\", got $out"; fails=$((fails + 1));; esac
  }
  commit() { GIT_COMMITTER_DATE="$1T12:00:00" git -C "$repo" commit -q --allow-empty -m "$2"; }
  git init -q -b main "$repo"; git -C "$repo" config user.name t; git -C "$repo" config user.email t@example.invalid; git -C "$repo" config commit.gpgsign false
  commit 2030-01-01 base; row "no join yet" "no join before"
  commit 2030-01-02 "chore(join): one"; first=$(git -C "$repo" rev-parse HEAD); row "a day with a join and no run" "MISSING: 2030-01-02"
  mkdir -p "$repo/.tmp-readiness"; printf 't\t%s\t1\t9\t1\n' "$first" > "$repo/.tmp-readiness/desktop-daily.tsv"; row "a red run does not count" "MISSING"
  printf 't\t%s\t0\t9\t0\n' "$first" >> "$repo/.tmp-readiness/desktop-daily.tsv"; row "a green run of the last join" "2030-01-02 has its whole Desktop run"
  commit 2030-01-02 "chore(join): two"; row "a later join of that day" "MISSING"
  commit 2030-01-03 "chore(join): today"; printf 't\t%s\t0\t9\t0\n' "$(git -C "$repo" rev-parse HEAD)" >> "$repo/.tmp-readiness/desktop-daily.tsv"
  row "a run that holds a later commit" "2030-01-02 has its whole Desktop run"
  rm -rf "$dir"
  if [ "$rows" -ne 6 ]; then echo "SELFTEST FAIL $rows of 6 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $rows rows, $fails red"
  [ "$fails" -eq 0 ]
}

case "${1:-}" in
  --self-test) daily_self_test;;
  --remind) daily_remind "$(cd "$here/.." && pwd -P)" "$(date +%F)";;
  "") daily_run "$(cd "$here/.." && pwd -P)";;
  *) echo "usage: desktop-daily.sh [--remind|--self-test]"; exit 64;;
esac
