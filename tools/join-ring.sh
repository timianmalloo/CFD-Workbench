#!/usr/bin/env bash
# The join's test-ring step (docs/coordination/join.json checks). Ruling 89 (DR-JOIN-1): a join whose merge changes no path
# under src/, tests/, tools/, cases/ and no *.csproj, *.slnx, global.json or Directory.*.props skips tools/run-tests.sh
# and prints `RING-SKIPPED docs-only: <changed paths, truncated>`. check-docs, the other join
# checks and the verify gates still run (they are their own join.json entries). The rule is derived from the join range
# (from the merge's first parent, merge^1, to HEAD — covering HEAD when it is the merge commit plus any post-merge
# repair commits before the join chore commit), never from a flag. Fail safe: a HEAD with no unjoined first-parent
# merge, or an unreadable range, runs the ring. A ring that is to run first waits until no Desktop harness is alive
# (Ruling 408), and is refused by name when one stays alive or the process list cannot be read.
#
#   tools/join-ring.sh              run, or skip, the ring for the current HEAD
#   tools/join-ring.sh --self-test  planted merges in a scratch repo (ring: every join; cost: about 1 s)
# Bash 3.2-safe. Exit: the ring's own exit status, 1 when the ring is refused, else 0.

# stdin: changed paths, one per line. Prints the code paths (those that need the ring), none when docs-only.
join_ring_code_paths() {
  grep -E '^(src|tests|tools|cases)/|(^|/)[^/]*\.csproj$|(^|/)[^/]*\.slnx$|(^|/)global\.json$|(^|/)Directory\.[^/]*\.props$' || true
}

# Prints "run" or "skip <paths>" for the repo at $1.
join_ring_decide() {
  local repo="$1" merge upstream paths code
  if git -C "$repo" rev-parse --verify -q 'HEAD^2' >/dev/null 2>&1; then
    merge="HEAD"
  else
    merge=$(git -C "$repo" rev-list --first-parent --merges -n 1 HEAD 2>/dev/null || true)
    if [ -z "$merge" ]; then echo "run not-a-merge"; return; fi
    # A chore(join) commit after the merge ends the search for it, so a repair made by hand under a kept hold does not
    # take the prefix chore(join) (Ruling 408 D6).
    if [ -n "$(git -C "$repo" log --first-parent --grep='^chore(join):' --format=%H "${merge}..HEAD" 2>/dev/null)" ]; then
      echo "run not-a-merge"; return
    fi
    upstream=$(git -C "$repo" rev-parse --verify -q '@{u}' 2>/dev/null || true)
    if [ -n "$upstream" ] && git -C "$repo" merge-base --is-ancestor "$merge" "$upstream" 2>/dev/null; then
      echo "run not-a-merge"; return
    fi
  fi
  if ! git -C "$repo" rev-parse --verify -q "${merge}^1" >/dev/null 2>&1; then echo "run diff-unreadable"; return; fi
  if ! paths=$(git -C "$repo" log -m --first-parent --name-only --pretty=format: "${merge}^1..HEAD" 2>/dev/null); then
    echo "run diff-unreadable"; return
  fi
  paths=$(printf '%s\n' "$paths" | grep . | sort -u || true)
  code=$(printf '%s\n' "$paths" | join_ring_code_paths)
  if [ -n "$code" ]; then echo "run code-changed"; return; fi
  paths=$(printf '%s\n' "$paths" | head -8 | tr '\n' ' ' || true)
  echo "skip ${paths:-none}"
}

# Prints the Windows process ids of the live Desktop harnesses, joined by commas, or nothing when there is none. Fails when
# the process list cannot be read: its command fails or passes 30 s, or the list names no process.
join_ring_desktop_pids() {
  local list
  list=$(timeout 30 ${JOIN_RING_PROCESSES:-ps -W} 2>/dev/null) || return 1
  # ps -W puts a state letter before the ids of some rows; the Windows id is the fourth number.
  printf '%s\n' "$list" | awk '
    $1 ~ /^[A-Z]$/ { $1 = ""; $0 = $0 }
    $4 !~ /^[0-9]+$/ { next }
    { rows++ }
    /CfdWorkbench\.Desktop\.Tests/ { pids = pids (pids == "" ? "" : ",") $4 }
    END { if (!rows) exit 1; if (pids != "") print pids }'
}

# Ruling 408 (T-24): no ring beside a live Desktop harness, because co-load turns its timing checks red. The ring has not
# started its own harness yet, so each one found here belongs to somebody else. Returns 0 after two quiet looks in a row,
# 30 s apart; refuses when a harness is still alive at look 120 (one hour).
join_ring_wait_for_desktop() {
  local looks=0 quiet=0 pids
  while :; do
    looks=$((looks + 1))
    if ! pids=$(join_ring_desktop_pids); then
      echo "RING-REFUSED desktop-list-unreadable: the process list cannot be read, so a live Desktop harness cannot be ruled out"
      return 1
    fi
    if [ -z "$pids" ]; then
      quiet=$((quiet + 1))
      if [ "$quiet" -ge 2 ]; then return 0; fi
    else
      quiet=0
      if [ "$looks" -ge "${JOIN_RING_LOOK_LIMIT:-120}" ]; then
        echo "RING-REFUSED desktop-harness-alive pid=$pids after $looks looks"
        return 1
      fi
      echo "RING-WAITS desktop-harness-alive pid=$pids look=$looks"
    fi
    sleep "${JOIN_RING_LOOK_SECONDS:-30}"
  done
}

join_ring_main() {
  local root verdict
  root="${JOIN_RING_ROOT:-$(cd "$(dirname "$0")/.." && pwd -P)}"
  verdict=$(join_ring_decide "$root")
  case "$verdict" in
    skip*) echo "RING-SKIPPED docs-only: ${verdict#skip }"; return 0;;
  esac
  join_ring_wait_for_desktop || return 1
  cd "$root"
  # tools/run-tests.sh is the whole ring; nothing else runs here, so it
  # printed every rule as a COST-MISS and added nothing (docs/proof/rdh/readiness.md).
  "${JOIN_RING_TESTS:-tools/run-tests.sh}"
}

join_ring_self_test() {
  local dir fails=0 total=0 base
  dir=$(mktemp -d "${TMPDIR:-/tmp}/join-ring-test.XXXXXX")
  expect() {  # label, repo, expected verdict prefix
    local got; got=$(join_ring_decide "$2"); total=$((total + 1))
    case "$got" in "$3"*) echo "SELFTEST PASS $1";; *) echo "SELFTEST FAIL $1: expected $3, got $got"; fails=$((fails + 1));; esac
  }
  # make_merge <repo> <path touched on the side branch>: main has one commit, a side branch changes <path>, merge --no-ff
  make_merge() {
    git init -q "$1"; git -C "$1" config user.email t@t; git -C "$1" config user.name t
    git -C "$1" config commit.gpgsign false
    echo base > "$1/README.md"; git -C "$1" add -A; git -C "$1" commit -qm base
    git -C "$1" checkout -qb side
    mkdir -p "$(dirname "$1/$2")"; echo x > "$1/$2"; git -C "$1" add -A; git -C "$1" commit -qm side
    git -C "$1" checkout -q - ; echo main > "$1/main.txt"; git -C "$1" add -A; git -C "$1" commit -qm main
    git -C "$1" merge -q --no-ff -m merge side
  }
  base="$dir"
  make_merge "$base/docs" docs/notes/a.md;                 expect "docs-only merge skips" "$base/docs" skip
  make_merge "$base/src" src/App/Program.cs;               expect "merge touching src/ runs" "$base/src" run
  make_merge "$base/tools" tools/join-ring.sh;             expect "merge touching tools/ runs" "$base/tools" run
  make_merge "$base/tests" tests/X/Y.cs;                   expect "merge touching tests/ runs" "$base/tests" run
  make_merge "$base/cases" cases/a.yaml;                   expect "merge touching cases/ runs" "$base/cases" run
  make_merge "$base/proj" docs/Thing.csproj;               expect "a .csproj anywhere runs" "$base/proj" run
  make_merge "$base/gj" global.json;                       expect "global.json runs" "$base/gj" run
  make_merge "$base/props" build/Directory.Build.props;    expect "Directory.*.props runs" "$base/props" run
  make_merge "$base/slnx" X.slnx;                          expect "a .slnx runs" "$base/slnx" run
  make_merge "$base/lookalike" docs/tools/readme.md;       expect "docs/tools/ is not tools/ (skips)" "$base/lookalike" skip
  printf '%s\n' '#!/usr/bin/env bash' 'echo RING-RUN' > "$base/stub-tests.sh"
  # The stub for the process list: at look N it prints the list that word N of PLAN names (after the last word, the last).
  printf '%s\n' '#!/usr/bin/env bash' 'n=$(( $(cat "$LOOKS" 2>/dev/null || echo 0) + 1 )); echo "$n" > "$LOOKS"' \
    'word=$(printf "%s\n" $PLAN | sed -n "${n}p"); word=${word:-${PLAN##* }}' \
    '[ "$word" = empty ] || echo "      PID    PPID    PGID     WINPID   TTY         UID    STIME COMMAND"' \
    'case "$word" in empty|header) exit 0;; esac' \
    'echo "    77001       0       0      11432  ?              0   Dec 19 C:\\Windows\\explorer.exe"' \
    'if [ "$word" = alive ]; then echo "S   77002       1   77002       4242  pty0      197609 17:13:02 /d/w/bin/CfdWorkbench.Desktop.Tests"; fi' \
    'if [ "$word" = alive ]; then echo "    77003       0       0       4343  ?              0 17:13:02 D:\\w\\bin\\CfdWorkbench.Desktop.Tests.exe"; fi' \
    '[ "$word" != broken ]' > "$base/stub-ps.sh"
  chmod +x "$base/stub-tests.sh" "$base/stub-ps.sh"
  ring_row() {  # label, repo, plan of the process list, expected last line of the output (a prefix), expected exit, expected looks
    local out code looks; rm -f "$base/looks"; total=$((total + 1))
    out=$(JOIN_RING_ROOT="$2" JOIN_RING_TESTS="$base/stub-tests.sh" JOIN_RING_PROCESSES="$base/stub-ps.sh" \
      JOIN_RING_LOOK_SECONDS=0 JOIN_RING_LOOK_LIMIT=3 LOOKS="$base/looks" PLAN="$3" join_ring_main); code=$?
    out=${out##*$'\n'}; looks=$(cat "$base/looks" 2>/dev/null || echo 0)
    if [ "${out#"$4"}" != "$out" ] && [ "$code" -eq "$5" ] && [ "$looks" -eq "$6" ]; then echo "SELFTEST PASS $1"
    else echo "SELFTEST FAIL $1: expected '$4', exit $5, $6 look(s); got '$out', exit $code, $looks look(s)"; fails=$((fails + 1)); fi
  }
  echo r > "$base/docs/docs/notes/repair.md"; git -C "$base/docs" add -A; git -C "$base/docs" commit -qm "docs repair"
  expect "docs-only merge + docs repair skips" "$base/docs" skip
  ring_row "docs-only prints RING-SKIPPED and takes no look" "$base/docs" "alive" "RING-SKIPPED docs-only:" 0 0
  mkdir -p "$base/src/docs"; echo r > "$base/src/docs/fix.md"; git -C "$base/src" add -A; git -C "$base/src" commit -qm "docs repair"
  expect "code merge + docs repair runs" "$base/src" "run code-changed"
  ring_row "code merge + docs repair, no Desktop harness: the ring" "$base/src" "gone" "RING-RUN" 0 2
  ring_row "a Desktop harness alive, then gone: the ring" "$base/src" "alive gone" "RING-RUN" 0 3
  ring_row "a Desktop harness between two looks: the ring waits for two quiet looks" "$base/src" "gone alive gone" "RING-RUN" 0 4
  ring_row "a Desktop harness alive to the end: refused, no ring" "$base/src" "alive" "RING-REFUSED desktop-harness-alive pid=4242,4343 " 1 3
  ring_row "a process list whose command fails: refused, no ring" "$base/src" "broken" "RING-REFUSED desktop-list-unreadable" 1 1
  ring_row "an empty process list: refused, no ring" "$base/src" "empty" "RING-REFUSED desktop-list-unreadable" 1 1
  ring_row "a process list with no process: refused, no ring" "$base/src" "header" "RING-REFUSED desktop-list-unreadable" 1 1
  mkdir -p "$base/lookalike/src"; echo x > "$base/lookalike/src/A.cs"; git -C "$base/lookalike" add -A; git -C "$base/lookalike" commit -qm "code repair"
  expect "docs-only merge + code repair runs" "$base/lookalike" "run code-changed"
  echo chore > "$base/docs/docs/notes/c.md"; git -C "$base/docs" add -A; git -C "$base/docs" commit -qm "chore(join): join-docs - audit"
  echo post > "$base/docs/docs/notes/p.md"; git -C "$base/docs" add -A; git -C "$base/docs" commit -qm "post-join docs"
  expect "post-join non-merge commit runs (fail safe)" "$base/docs" "run not-a-merge"
  local nonmerge; nonmerge=$(git -C "$base/docs" rev-parse HEAD~4)
  git -C "$base/docs" checkout -q "$nonmerge";             expect "a non-merge HEAD runs (fail safe)" "$base/docs" run
  rm -rf "$dir"
  echo "SELFTEST $((total - fails))/$total cases"
  [ "$fails" -eq 0 ]
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  if [ "${1:-}" = "--self-test" ]; then join_ring_self_test; exit $?; fi
  join_ring_main; exit $?
fi
