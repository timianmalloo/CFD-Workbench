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

# Prints the load of the machine and its five heaviest processes, by name only, from one sample of 1 s. The load is the
# number of busy CPUs, the quantity that the Desktop harness prints as load= on Windows (OtherBusyCpus in WorkbenchTests.cs);
# the harness takes it over its check and leaves its own CPU out, this sample takes 1 s and counts every process.
join_ring_machine() {
  local try line
  # typeperf can print extra columns for processes that end in the sample; the names then fit no value, so it samples again.
  for try in 1 2 3; do
    line=$(join_ring_machine_sample)
    case "$line" in *"heaviest=not recorded") ;; *) break;; esac
  done
  echo "$line"
}

join_ring_machine_sample() {
  timeout 10 ${JOIN_RING_LOAD:-typeperf '\Process(*)\% Processor Time' -sc 1} 2>/dev/null | awk -F '","' '
    { sub(/\r$/, "") }
    /^"\(PDH/ {
      columns = NF
      for (i = 2; i <= NF; i++) {
        name[i] = $i; sub(/^.*\\Process\(/, "", name[i]); sub(/\)\\.*$/, "", name[i]); sub(/#[0-9]+$/, "", name[i])
        gsub(/[^A-Za-z0-9._-]/, "_", name[i])
      }
    }
    /^"[0-9]/ {   # Idle is the first process and _Total the last, whatever stands between them
      values = NF; idle = $2 / 100; total = $NF; sub(/"$/, "", total); total /= 100
      for (i = 3; i < NF; i++) if ($i > 0) cpus[name[i]] += $i / 100
    }
    END {
      if (name[2] != "Idle" || name[columns] != "_Total" || total <= 0) { print "load=not recorded"; exit }
      printf "load=%.2f source=busy-cpus-1s heaviest=", total - idle
      if (values != columns) { print "not recorded"; exit }
      for (rank = 1; rank <= 5; rank++) {
        top = ""
        for (n in cpus) if (cpus[n] > 0 && (top == "" || cpus[n] > cpus[top])) top = n
        if (top == "") break
        printf "%s%s:%.2f", (rank == 1 ? "" : ","), top, cpus[top]; delete cpus[top]
      }
      print ""
    }'
}

# repo, what was found. Appends one line to the log of the waits. A log that cannot be written stops nothing.
join_ring_log() {
  local log="${JOIN_RING_LOG:-$1/.tmp-cfd/join-ring-wait.log}"
  { mkdir -p "$(dirname "$log")" && echo "$(date -u +%FT%TZ) $2 $(join_ring_machine)" >> "$log"; } 2>/dev/null || true
}

# repo. Prints the first five checks that the harness logs of the run name as failed.
join_ring_failed_checks() {
  cat "$1"/.tmp-tests/*-harness.log 2>/dev/null | awk '
    /^FAIL / { sub(/:$/, "", $2); gsub(/[^A-Za-z0-9._-]/, "_", $2); if (!seen[$2]++ && ++n <= 5) names = names (n == 1 ? "" : ",") $2 }
    END { print (n ? names : "not named") }'
}

# The way back after a stop behind the derive. It goes to stderr, because the join prints the last eight lines, stderr last.
join_ring_recovery() {
  echo "RECOVERY 1: the merge stands. The join may have derived docs/docs-index.js, and --continue refuses a modified file (exit 12, COORD-JOIN-DIRTY-PRIMARY)." >&2
  echo "RECOVERY 2: when docs/docs-index.js is the one modified file, run git checkout -- docs/docs-index.js, then the join with --continue." >&2
}

# Ruling 408 (T-24): no ring beside a live Desktop harness, because co-load turns its timing checks red. The ring has not
# started its own harness yet, so each one found here belongs to somebody else. Returns 0 after two quiet looks in a row,
# 30 s apart; refuses when a harness is still alive at look 120 (one hour), the backstop. Each look is written to the log.
join_ring_wait_for_desktop() {  # repo
  local looks=0 quiet=0 pids
  while :; do
    looks=$((looks + 1))
    if ! pids=$(join_ring_desktop_pids); then
      join_ring_log "$1" "look=$looks desktop-list-unreadable"
      echo "RING-REFUSED desktop-list-unreadable: the process list cannot be read, so a live Desktop harness cannot be ruled out"
      return 1
    fi
    join_ring_log "$1" "look=$looks ${pids:+desktop-harness-alive pid=}${pids:-quiet}"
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
  local root verdict code=0
  root="${JOIN_RING_ROOT:-$(cd "$(dirname "$0")/.." && pwd -P)}"
  verdict=$(join_ring_decide "$root")
  case "$verdict" in
    skip*) echo "RING-SKIPPED docs-only: ${verdict#skip }"; return 0;;
  esac
  if ! join_ring_wait_for_desktop "$root"; then join_ring_recovery; return 1; fi
  cd "$root"
  # tools/run-tests.sh is the whole ring; nothing else runs here, so it
  # printed every rule as a COST-MISS and added nothing (docs/proof/rdh/readiness.md).
  "${JOIN_RING_TESTS:-tools/run-tests.sh}" || code=$?
  if [ "$code" -ne 0 ]; then
    join_ring_log "$root" "ring-red exit=$code failed=$(join_ring_failed_checks "$root")"
    join_ring_recovery
  fi
  return "$code"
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
    '[ "$n" -le 10 ] || word=broken   # the bound of this self-test: a wait with no limit ends here as a named red' \
    '[ "$word" = empty ] || echo "      PID    PPID    PGID     WINPID   TTY         UID    STIME COMMAND"' \
    'case "$word" in empty|header) exit 0;; esac' \
    'echo "    77001       0       0      11432  ?              0   Dec 19 C:\\Windows\\explorer.exe"' \
    'if [ "$word" = alive ]; then echo "S   77002       1   77002       4242  pty0      197609 17:13:02 /d/w/bin/CfdWorkbench.Desktop.Tests"; fi' \
    'if [ "$word" = alive ]; then echo "    77003       0       0       4343  ?              0 17:13:02 D:\\w\\bin\\CfdWorkbench.Desktop.Tests.exe"; fi' \
    '[ "$word" != broken ]' > "$base/stub-ps.sh"
  # The stub for the machine load: 12.70 CPUs in all, 5.00 of them idle.
  printf '%s\n' '#!/usr/bin/env bash' '[ "${LOADPLAN:-}" != broken ] || exit 1' \
    "printf '%s\r\n' '' '\"(PDH-CSV 4.0)\",\"\\\\HOST\\Process(Idle)\\% Processor Time\",\"\\\\HOST\\Process(a#1)\\% Processor Time\",\"\\\\HOST\\Process(dotnet)\\% Processor Time\",\"\\\\HOST\\Process(dotnet#1)\\% Processor Time\",\"\\\\HOST\\Process(b)\\% Processor Time\",\"\\\\HOST\\Process(Memory Compression)\\% Processor Time\",\"\\\\HOST\\Process(c)\\% Processor Time\",\"\\\\HOST\\Process(d)\\% Processor Time\",\"\\\\HOST\\Process(_Total)\\% Processor Time\"'" \
    'extra=; [ "${LOADPLAN:-}" != uneven ] || extra=",\"-1\""' \
    "printf '%s\r\n' '\"12/29/2026 20:29:32.832\",\"500.0\"'\"\$extra\"',\"120.0\",\"100.0\",\"150.0\",\"300.0\",\"50.0\",\"40.0\",\"10.0\",\"1270.0\"' 'Exiting, please wait...'" > "$base/stub-load.sh"
  printf '%s\n' '#!/usr/bin/env bash' 'mkdir -p .tmp-tests' 'echo "FAIL T_Slow: frame 9 wrote 0 values" > .tmp-tests/Desktop-harness.log' \
    'echo RING-RED; exit 3' > "$base/stub-red.sh"
  chmod +x "$base"/stub-*.sh
  ring_row() {  # label, repo, plan of the process list, a line the output holds (its start), expected exit, expected looks, one more line
    local out code looks nl=$'\n'; rm -f "$base/looks" "$base/wait.log"; total=$((total + 1))
    out=$(JOIN_RING_ROOT="$2" JOIN_RING_TESTS="$base/${TESTS:-stub-tests.sh}" JOIN_RING_PROCESSES="$base/stub-ps.sh" \
      JOIN_RING_LOAD="$base/stub-load.sh" JOIN_RING_LOG="${WAITLOG:-$base/wait.log}" \
      JOIN_RING_LOOK_SECONDS=0 JOIN_RING_LOOK_LIMIT=3 LOOKS="$base/looks" PLAN="$3" join_ring_main 2>&1); code=$?
    looks=$(cat "$base/looks" 2>/dev/null || echo 0)
    case "$nl$out" in *"$nl$4"*"${7:+$nl$7}"*) [ "$code" -eq "$5" ] && [ "$looks" -eq "$6" ];; *) false;; esac
    if [ $? -eq 0 ]; then echo "SELFTEST PASS $1"
    else echo "SELFTEST FAIL $1: expected '$4'${7:+ and '$7'}, exit $5, $6 look(s); got '$out', exit $code, $looks look(s)"; fails=$((fails + 1)); fi
  }
  log_row() {  # label, what each line of the log holds after its time, expected lines: reads the log that the last ring_row left
    local lines whole; total=$((total + 1))
    whole=$(grep -c '' "$base/wait.log" 2>/dev/null); lines=$(grep -cE "^[0-9-]{10}T[0-9:]{8}Z $2\$" "$base/wait.log" 2>/dev/null)
    if [ "${lines:-0}" -eq "$3" ]; then echo "SELFTEST PASS $1"
    else echo "SELFTEST FAIL $1: expected $3 line(s) '$2'; got ${lines:-0} of ${whole:-0}: $(tail -1 "$base/wait.log" 2>/dev/null)"; fails=$((fails + 1)); fi
  }
  local machine='load=7\.70 source=busy-cpus-1s heaviest=b:3\.00,dotnet:2\.50,a:1\.20,Memory_Compression:0\.50,c:0\.40'
  local restore='RECOVERY 2: when docs/docs-index.js is the one modified file, run git checkout -- docs/docs-index.js'
  echo r > "$base/docs/docs/notes/repair.md"; git -C "$base/docs" add -A; git -C "$base/docs" commit -qm "docs repair"
  expect "docs-only merge + docs repair skips" "$base/docs" skip
  ring_row "docs-only prints RING-SKIPPED and takes no look" "$base/docs" "alive" "RING-SKIPPED docs-only:" 0 0
  mkdir -p "$base/src/docs"; echo r > "$base/src/docs/fix.md"; git -C "$base/src" add -A; git -C "$base/src" commit -qm "docs repair"
  expect "code merge + docs repair runs" "$base/src" "run code-changed"
  ring_row "code merge + docs repair, no Desktop harness: the ring" "$base/src" "gone" "RING-RUN" 0 2
  ring_row "a Desktop harness alive, then gone: the ring" "$base/src" "alive gone" "RING-RUN" 0 3
  ring_row "a Desktop harness between two looks: the ring waits for two quiet looks" "$base/src" "gone alive gone" "RING-RUN" 0 4
  log_row "each look writes the time, what it found, the load and the five heaviest" "look=[0-9]+ (quiet|desktop-harness-alive pid=4242,4343) $machine" 4
  ring_row "a Desktop harness alive to the end: refused, no ring" "$base/src" "alive" "RING-REFUSED desktop-harness-alive pid=4242,4343 " 1 3
  log_row "a refused wait writes one line for each look" "look=[0-9]+ desktop-harness-alive pid=4242,4343 $machine" 3
  ring_row "a refused ring says how to restore the index" "$base/src" "alive" "RING-REFUSED " 1 3 "$restore"
  TESTS=stub-red.sh ring_row "a red ring says how to restore the index, and keeps its exit" "$base/src" "gone" "RING-RED" 3 2 "$restore"
  log_row "a red ring writes the check that failed, the load and the five heaviest" "ring-red exit=3 failed=T_Slow $machine" 1
  LOADPLAN=broken ring_row "a load that cannot be read does not stop the ring" "$base/src" "gone" "RING-RUN" 0 2
  log_row "a load that cannot be read is not recorded, never 0" "look=[0-9]+ quiet load=not recorded" 2
  LOADPLAN=uneven ring_row "names that fit no value do not stop the ring" "$base/src" "gone" "RING-RUN" 0 2
  log_row "names that fit no value are not recorded, and the load is" "look=[0-9]+ quiet load=7\.70 source=busy-cpus-1s heaviest=not recorded" 2
  WAITLOG="$base" ring_row "a log that cannot be written does not stop the ring" "$base/src" "gone" "RING-RUN" 0 2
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
