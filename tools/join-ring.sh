#!/usr/bin/env bash
# The join's test-ring step (docs/coordination/join.json checks). Ruling 89 (DR-JOIN-1): a join whose merge changes no path
# under src/, tests/, tools/, cases/, .github/workflows/, no part of the join tool, and no *.csproj, *.slnx, global.json or Directory.*.props skips tools/run-tests.sh
# and prints `RING-SKIPPED docs-only: <changed paths, truncated>`. check-docs, the other join
# checks and the verify gates still run (they are their own join.json entries). The rule is derived from the join range
# (from the merge's first parent, merge^1, to HEAD — covering HEAD when it is the merge commit plus any post-merge
# repair commits before the join chore commit), never from a flag. Fail safe: a HEAD with no unjoined first-parent
# merge, or an unreadable range, runs the ring. A ring that is to run first waits until no Desktop harness is alive
# (Ruling 408), and is refused by name when one stays alive or the process list cannot be read. While a join holds the
# machine, only the join's own ring runs (join_ring_may_start).
#
#   tools/join-ring.sh              run, or skip, the ring for the current HEAD
#   tools/join-ring.sh --self-test  planted merges, samples and holds in a scratch repo (ring: every join; cost: about 40 s
#                                   beside other work, seven groups of rows at once)
# With CFDW_HOSTED_RUN=<run id> the join rests on a hosted run of the exact merge (Rulings 433 and 436): the run is judged by
# tools/check-hosted-run.py, and the laptop builds and runs tools/laptop-checks.sh alone. A refused run is a red; the whole ring
# is not run in its place, so that nobody takes one for the other. The readiness ring follows in both cases.
# When the last daily Desktop run was red (tools/desktop-daily.sh), such a join runs the whole Desktop harness here too (Ruling 480).
# CFDW_QUIET_SINCE=<seconds of the epoch>: since when the join lets no step of an author start. The timed checks wait until 60 s have
# passed since then; what the join does before them counts, so a join waits only for the rest.
# Bash 3.2-safe. Exit: the ring's own exit status, 1 when the ring is refused, else 0.

JOIN_RING_HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"

# stdin: changed paths, one per line. Prints the code paths (those that need the ring), none when docs-only.
join_ring_code_paths() {
  grep -E '^(src|tests|tools|cases|\.github/workflows)/|^docs/ai-forward-pack/scripts/conductor-join\.py$|^docs/coordination/join\.json$|(^|/)[^/]*\.csproj$|(^|/)[^/]*\.slnx$|(^|/)global\.json$|(^|/)Directory\.[^/]*\.props$' || true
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

# repo. Prints the folder of the primary checkout, also for a worktree of it. Fails when git cannot name it.
join_ring_primary() {
  local common bare
  [ -n "${1:-}" ] || return 1
  bare=$(git -C "$1" rev-parse --is-bare-repository 2>/dev/null) || return 1
  [ "$bare" = false ] || return 1
  common=$(git -C "$1" rev-parse --path-format=absolute --git-common-dir 2>/dev/null) || return 1
  (cd "$common/.." 2>/dev/null && pwd -P)
}

# repo. Ruling 410 (V-01): nothing builds or tests while a join holds the machine. The hold is a file of the primary checkout,
# so it binds each worktree too. Returns 0 when the start may go on; otherwise it prints why it is refused and returns 1.
# The join itself passes its hold by two things together: the Runner's join script sets CFDW_JOIN_RUN=1, and the start is in
# the primary checkout. Neither passes alone.
join_ring_may_start() {
  local primary hold_dir hold owner
  if ! primary=$(join_ring_primary "$1"); then
    echo "RUN-REFUSED join-hold-unreadable: git cannot name the primary checkout of $1, so the hold of a join cannot be ruled out"
    return 1
  fi
  hold_dir="$primary/.tmp-cfd"
  if [ -e "$hold_dir" ] || [ -L "$hold_dir" ]; then
    if [ ! -d "$hold_dir" ] || [ ! -r "$hold_dir" ] || [ ! -x "$hold_dir" ]; then
      echo "RUN-REFUSED join-hold-unreadable: $hold_dir cannot be read, so the hold of a join cannot be ruled out"
      return 1
    fi
  fi
  hold="$hold_dir/JOIN-HOLD"
  if [ ! -e "$hold" ] && [ ! -L "$hold" ]; then return 0; fi
  if [ ! -f "$hold" ] || [ ! -r "$hold" ] || ! owner=$(head -1 "$hold" 2>/dev/null); then
    echo "RUN-REFUSED join-hold-unreadable: $hold exists but cannot be read"
    return 1
  fi
  if [ "${CFDW_JOIN_RUN:-}" = 1 ] && [ "$primary" -ef "$1" ]; then return 0; fi
  echo "RUN-REFUSED join-hold: $hold exists, a join holds the machine; start again when it is gone"
  echo "HOLD-OWNER $(printf '%s' "$owner" | tr -cd '[:print:]' | cut -c1-120)"
  echo "HOLD-RELEASE only the Runner of that join removes it, also after a crash or a reboot, and never by its age:"
  echo "HOLD-RELEASE first the join is continued to its end, or its unpushed merge is backed out; then the file is removed."
  return 1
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
  # typeperf can print extra columns for processes that end in the sample, no value, or -1; the busier the machine, the more
  # often. So it samples again after each sample that lacks the load or the names.
  for try in 1 2 3; do
    line=$(join_ring_machine_sample)
    case "$line" in *"not recorded") ;; *) break;; esac
  done
  echo "$line"
}

# The load comes from one counter, the busy share of all CPUs in percent, times the number of CPUs. It is column 2, before
# the columns of the processes, so an extra column of a process cannot move it.
join_ring_machine_sample() {
  timeout 10 ${JOIN_RING_LOAD:-typeperf '\Processor(_Total)\% Processor Time' '\Process(*)\% Processor Time' -sc 1} 2>/dev/null |
    awk -F '","' -v online="${JOIN_RING_CPUS:-$(getconf _NPROCESSORS_ONLN 2>/dev/null)}" '
    { sub(/"?\r?$/, "") }
    /^"\(PDH/ {
      columns = NF; machine_first = index($2, "Processor(_Total)") > 0
      for (i = 3; i <= NF; i++) {
        name[i] = $i; sub(/^[^(]*\(/, "", name[i]); sub(/\)\\.*$/, "", name[i]); sub(/#[0-9]+$/, "", name[i])
        gsub(/[^A-Za-z0-9._-]/, "_", name[i])
      }
    }
    /^"[0-9]/ {
      values = NF; percent = $2
      for (i = 3; i <= NF; i++) if (name[i] != "Idle" && name[i] != "_Total" && $i > 0) cpus[name[i]] += $i / 100
    }
    END {
      if (!machine_first || percent !~ /^[0-9]+(\.[0-9]+)?$/ || online !~ /^[1-9][0-9]*$/) { print "load=not recorded"; exit }
      printf "load=%.2f source=busy-cpus-1s heaviest=", percent / 100 * online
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
  echo "RECOVERY 1: in a join, the merge stands. The join may have derived docs/docs-index.js, and --continue refuses a modified file (exit 12, COORD-JOIN-DIRTY-PRIMARY)." >&2
  echo "RECOVERY 2: when docs/docs-index.js is the one modified file, run git checkout -- docs/docs-index.js, then the join with --continue." >&2
}

# command... Runs one step of the join behind the derive; a red one prints the way back and keeps its exit.
join_ring_step() {
  local code=0
  "$@" || code=$?
  if [ "$code" -ne 0 ]; then join_ring_recovery; fi
  return "$code"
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

# log. Prints the figures of the timed checks and of the plan drag, which the join puts into its audit entry. A check has a capital
# letter; the lower-case names are the made-up samples of the check of the median.
join_ring_figures() { grep -E '^(FIGURES [A-Z]|MEASURE (free-drag|plan held-drag) )' "$1" | sed 's/; canvas .*//'; }
join_ring_hosted_judge() { "$(bash tools/ensure-python.sh --check)" tools/check-hosted-run.py --run "$1"; }
join_ring_build() { dotnet build CFDWorkbench.slnx -c Release -nologo -v q; }
join_ring_build_desktop() { dotnet build tests/CfdWorkbench.Desktop.Tests -c Release -nologo -v q; }
join_ring_laptop() { bash tools/laptop-checks.sh; }
join_ring_remind() { bash tools/desktop-daily.sh --remind; }
join_ring_desktop_owed() { "$(bash "$JOIN_RING_HERE/ensure-python.sh" --check)" "$JOIN_RING_HERE/join_hosted.py" --desktop-owed .; }
join_ring_sleep() { sleep "$1"; }

# The whole Desktop harness, as the daily run has it. Its timed checks are in it.
join_ring_desktop_whole() {
  local exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests log=.tmp-readiness/desktop-owed.log rc=0
  [ -f "$exe.exe" ] && exe="$exe.exe"
  CFD_DESKTOP_SLOTS_BASELINE=$(( $(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2) / 2 )) "$exe" --harness < /dev/null > "$log" 2>&1 || rc=$?
  grep '^FAIL ' "$log" | cut -c1-300
  echo "DESKTOP-WHOLE $(grep -c '^PASS ' "$log") passed, $(grep -c '^FAIL ' "$log") failed, exit $rc"
  [ "$rc" -eq 0 ] && grep -q '^PASS ' "$log" && ! grep -q '^FAIL ' "$log"
}

# command that builds it. The last daily Desktop run was red: no join passes before that harness is green here (Ruling 480).
join_ring_desktop_debt() {
  local owed=0
  join_ring_desktop_owed || owed=$?
  case "$owed" in
    0) ;;
    3) if ! "$1"; then echo "RING-RED build failed"; return 1; fi
       if ! join_ring_desktop_whole; then echo "RING-RED the whole Desktop harness, which was red in the last daily run"; return 1; fi;;
    *) echo "RING-RED the daily Desktop record cannot be read"; return 1;;
  esac
}

# The rest of the 60 s of quiet before the timed checks.
join_ring_settle() {
  local since="${CFDW_QUIET_SINCE:-}" now rest=60
  [ -n "$since" ] || return 0
  now=$(date +%s)
  case "$since" in *[!0-9]*) ;; *) [ "$since" -gt "$now" ] || rest=$((60 - (now - since)));; esac
  if [ "$rest" -gt 0 ]; then echo "RING-SETTLE $rest s before the timed checks"; join_ring_sleep "$rest"; fi
}

# run id, what its judge said. What the audit entry says: the run, each thing that this join took from it by name (tools/join_hosted.py),
# and the notes of the judge: a red attempt before this one, the slow suites. A line of another commit is of another join.
join_ring_tell() {
  local head took count note
  mkdir -p .tmp-readiness
  head=$(git rev-parse HEAD 2>/dev/null)
  took=$(awk -v head="$head" -v run="$1" '$1 == head && $2 == run { $1 = ""; $2 = ""; sub(/^ +/, ""); print }' .tmp-readiness/hosted-took.txt 2>/dev/null | sort -u)
  count=$(printf '%s\n' "$took" | grep -c .)
  if [ "$count" -eq 0 ]; then echo "$1" > .tmp-readiness/hosted-run.txt
  else echo "$1, which showed $count thing(s) that did not run here: $(printf '%s' "$took" | paste -sd';' - | sed 's/;/; /g')" > .tmp-readiness/hosted-run.txt; fi
  note=$(printf '%s\n' "${2:-}" | tr -d '\r' | sed -n 's/^HOSTED-NOTE //p' | paste -sd'|' - | sed 's/|/; /g')
  if [ -n "$note" ]; then echo "$(cat .tmp-readiness/hosted-run.txt). Of that run: $note" > .tmp-readiness/hosted-run.txt; fi
}

# run id, in the repo. The join that rests on a hosted run.
join_ring_hosted() {
  local told
  if told=$(join_ring_hosted_judge "$1"); then printf '%s\n' "$told"; else printf '%s\n' "$told"; echo "RING-RED the hosted run $1 does not stand for this merge"; return 1; fi
  join_ring_tell "$1" "$told"   # judged: conductor-join.py puts it into the audit entry
  unset CFDW_JOIN_RUN
  if ! join_ring_build; then echo "RING-RED build failed"; return 1; fi
  join_ring_settle
  if ! join_ring_laptop; then echo "RING-RED a check of the laptop"; return 1; fi
  if ! join_ring_desktop_debt true; then return 1; fi   # it is built already
  echo "RING-GREEN on the hosted run $1 and the checks of the laptop"
}

# repo. What an earlier join left for its audit entry does not belong to this one.
join_ring_forget() { rm -f "$1/.tmp-readiness/laptop-figures.txt" "$1/.tmp-readiness/hosted-run.txt"; }

join_ring_main() {
  local root verdict code=0
  root="${JOIN_RING_ROOT:-$(cd "$(dirname "$0")/.." && pwd -P)}"
  verdict=$(join_ring_decide "$root")
  case "$verdict" in
    skip*) join_ring_forget "$root"
      # A documents join takes its checks by name too, so its audit entry names them; the run was judged by each of them.
      if [ -n "${CFDW_HOSTED_RUN:-}" ] && grep -q "^$(git -C "$root" rev-parse HEAD) $CFDW_HOSTED_RUN " "$root/.tmp-readiness/hosted-took.txt" 2>/dev/null; then (cd "$root" && join_ring_tell "$CFDW_HOSTED_RUN" "$(join_ring_hosted_judge "$CFDW_HOSTED_RUN")"); fi
      # Documents pass no red of the daily Desktop run either. Nothing is built and nobody waits when there is none.
      if (cd "$root" && join_ring_desktop_owed > /dev/null); then echo "RING-SKIPPED docs-only: ${verdict#skip }"; return 0; fi
      if ! join_ring_may_start "$root" || ! join_ring_wait_for_desktop "$root"; then return 1; fi
      cd "$root"; export CFD_REQUIRE_GPU=1; unset CFD_HOSTED_RUN CFDW_JOIN_RUN
      if ! join_ring_desktop_debt join_ring_build_desktop; then return 1; fi
      echo "RING-SKIPPED docs-only, after the whole Desktop harness that was owed: ${verdict#skip }"; return 0;;
  esac
  if ! join_ring_may_start "$root" || ! join_ring_wait_for_desktop "$root"; then return 1; fi
  cd "$root"
  join_ring_remind
  join_ring_forget "$root"
  # Ruling 437: the GPU checks are red on the software adapter, also in the whole ring. And no check is left to a laptop: this is it.
  export CFD_REQUIRE_GPU=1; unset CFD_HOSTED_RUN
  if [ -n "${CFDW_HOSTED_RUN:-}" ]; then join_ring_hosted "$CFDW_HOSTED_RUN"; return $?; fi
  # tools/run-tests.sh is the whole ring; nothing else runs here, so it
  # printed every rule as a COST-MISS and added nothing (docs/proof/rdh/readiness.md).
  "${JOIN_RING_TESTS:-tools/run-tests.sh}" || code=$?
  # The figures of the timed checks, for the audit entry of the join (tools/laptop-checks.sh writes the same file).
  if [ -f .tmp-tests/Desktop-harness.log ]; then mkdir -p .tmp-readiness; join_ring_figures .tmp-tests/Desktop-harness.log > .tmp-readiness/laptop-figures.txt; fi
  if [ "$code" -ne 0 ]; then
    join_ring_log "$root" "ring-red exit=$code failed=$(join_ring_failed_checks "$root")"
  fi
  return "$code"
}

# A self-test builds its own scratch joins, and a join runs it in the join's own environment (join 41: with the id of the real run,
# 13 rows were red). So each self-test of a join sets these variables first and then clears them: without the clearing it is red
# everywhere, and not first in a real join.
join_ring_own_environment() {
  export CFDW_HOSTED_RUN=7654321 CFDW_HOSTED_PROOF_READ=nobody CFDW_JOIN_RUN=1 CFDW_QUIET_SINCE=1 CFD_HOSTED_RUN=1 CFD_REQUIRE_GPU=1 CFD_TEST_ONLY=none
  join_ring_clear_environment
}
join_ring_clear_environment() { unset CFDW_HOSTED_RUN CFDW_HOSTED_PROOF_READ CFDW_JOIN_RUN CFDW_QUIET_SINCE CFD_HOSTED_RUN CFD_REQUIRE_GPU CFD_TEST_ONLY; }

join_ring_self_test() {
  join_ring_own_environment
  local dir base repo here work out name wanted got other status total=0 fails=0
  dir=$(mktemp -d "${TMPDIR:-/tmp}/join-ring-test.XXXXXX") || return 1; base="$dir"; repo="$base/repo"
  here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
  result() {  # exit status of the row's test, label, what was expected and got
    if [ "$1" -eq 0 ]; then echo "SELFTEST PASS $2"; else echo "SELFTEST FAIL $2: $3"; fi
  }
  # The rows of a group share a copy of the scratch repo and the files of their stubs; the groups run side by side.
  group() {  # the function that holds the rows
    mkdir "$base/$1"
    ( work="$base/$1"; repo="$work/repo"; cp -r "$base/repo" "$repo"; "$1"; echo "GROUP-END $?" ) > "$base/$1/out" 2>&1 &
  }
  # All planted histories are branches of one scratch repo that one git fast-import writes: a git process for each planted
  # commit took most of the time of this self-test. No row reads the work tree, so HEAD moves by its file alone.
  on() { echo "ref: refs/heads/$1" > "$repo/.git/HEAD"; }
  plant() {  # new branch, its parent or "", the merged branch or "", message, changed paths...
    printf 'commit refs/heads/%s\ncommitter t <t@t> 1700000000 +0000\ndata %d\n%s\n' "$1" "${#4}" "$4"
    if [ -n "$2" ]; then printf 'from refs/heads/%s\n' "$2"; fi
    if [ -n "$3" ]; then printf 'merge refs/heads/%s\n' "$3"; fi
    shift 4
    printf 'M 100644 inline %s\ndata 2\nx\n\n' "$@"
  }
  plant_merge() {  # new branch, the path that its side branch changes
    plant "$1-side" base "" side "$2"
    plant "$1" main-tip "$1-side" merge "$2"
  }
  expect() {  # label, branch, expected verdict prefix
    local got; on "$2"; got=$(join_ring_decide "$repo")
    case "$got" in "$3"*) result 0 "$1";; *) result 1 "$1" "expected $3, got $got";; esac
  }
  git init -q "$repo"
  {
    plant base "" "" base README.md
    plant main-tip base "" main main.txt
    plant_merge docs docs/notes/a.md
    plant docs-repair docs "" "docs repair" docs/notes/repair.md
    plant docs-chore docs-repair "" "chore(join): join-docs - audit" docs/notes/c.md
    plant docs-post docs-chore "" "post-join docs" docs/notes/p.md
    plant_merge src src/App/Program.cs
    plant src-repair src "" "docs repair" docs/fix.md
    plant_merge tools tools/join-ring.sh
    plant_merge tests tests/X/Y.cs
    plant_merge cases cases/a.yaml
    plant_merge proj docs/Thing.csproj
    plant_merge gj global.json
    plant_merge props build/Directory.Build.props
    plant_merge slnx X.slnx
    plant_merge lookalike docs/tools/readme.md
    plant_merge workflow .github/workflows/tests.yml
    plant_merge conductor docs/ai-forward-pack/scripts/conductor-join.py
    plant_merge contract docs/coordination/join.json
    plant lookalike-repair lookalike "" "code repair" src/A.cs
  } | git -C "$repo" fast-import --quiet
  path_rows() {
    expect "docs-only merge skips" docs skip
    expect "merge touching src/ runs" src "run code-changed"
    expect "merge touching tools/ runs" tools "run code-changed"
    expect "merge touching tests/ runs" tests "run code-changed"
    expect "merge touching cases/ runs" cases "run code-changed"
    expect "a .csproj anywhere runs" proj "run code-changed"
    expect "global.json runs" gj "run code-changed"
    expect "Directory.*.props runs" props "run code-changed"
    expect "a .slnx runs" slnx "run code-changed"
    expect "docs/tools/ is not tools/ (skips)" lookalike skip
    expect "a workflow runs" workflow "run code-changed"
    expect "the join tool runs" conductor "run code-changed"
    expect "the join's list of steps runs" contract "run code-changed"
  }
  range_rows() {
    expect "docs-only merge + docs repair skips" docs-repair skip
    expect "code merge + docs repair runs" src-repair "run code-changed"
    expect "docs-only merge + code repair runs" lookalike-repair "run code-changed"
    expect "post-join non-merge commit runs (fail safe)" docs-post "run not-a-merge"
    expect "a non-merge HEAD runs (fail safe)" main-tip "run not-a-merge"
  }

  printf '%s\n' '#!/usr/bin/env bash' 'echo "RING-RUN join=[${CFDW_JOIN_RUN:-}]"' > "$base/stub-tests.sh"
  # The stubs for the process list and for the load: call N answers by word N of the plan (after the last word, the last).
  local word='n=0; [ ! -f "$seen" ] || read -r n < "$seen"; n=$((n + 1)); echo "$n" > "$seen"; left=$n
    while [ "$left" -gt 1 ] && [ $# -gt 1 ]; do shift; left=$((left - 1)); done; word=$1'
  printf '%s\n' '#!/usr/bin/env bash' 'seen="$LOOKS"; set -- $PLAN' "$word" \
    '[ "$n" -le 10 ] || word=broken   # the bound of this self-test: a wait with no limit ends here as a named red' \
    '[ "$word" = empty ] || echo "      PID    PPID    PGID     WINPID   TTY         UID    STIME COMMAND"' \
    'case "$word" in empty|header) exit 0;; esac' \
    'echo "    77001       0       0      11432  ?              0   Dec 19 C:\\Windows\\explorer.exe"' \
    'if [ "$word" = alive ]; then echo "S   77002       1   77002       4242  pty0      197609 17:13:02 /d/w/bin/CfdWorkbench.Desktop.Tests"; fi' \
    'if [ "$word" = alive ]; then echo "    77003       0       0       4343  ?              0 17:13:02 D:\\w\\bin\\CfdWorkbench.Desktop.Tests.exe"; fi' \
    '[ "$word" != broken ]' > "$base/stub-ps.sh"
  # The machine is 38.5 % busy, which is 7.70 of 20 CPUs; _Total less Idle is 8.00, so a load of two columns is seen. The word uneven prints one value more than names, as typeperf does.
  printf '%s\n' '#!/usr/bin/env bash' 'seen="$LOOKS.load"; set -- ${LOADPLAN:-good}' "$word" \
    'machine=38.5; extra=' \
    'case "$word" in broken) exit 1;; negative) machine=-1;; blank) machine=" ";; uneven) extra=",\"-1\"";; esac' \
    'echo; printf "\"(PDH-CSV 4.0)\",\"\\\\\\\\host\\\\Processor(_Total)\\\\%% Processor Time\""' \
    'for name in Idle "a#1" dotnet "dotnet#1" b "Memory Compression" c d _Total; do printf ",\"\\\\\\\\host\\\\Process(%s)\\\\%% Processor Time\"" "$name"; done; printf "\r\n"' \
    "printf '%s\r\n' '\"12/29/2026 20:29:32.832\",\"'\"\$machine\"'\",\"500.0\"'\"\$extra\"',\"120.0\",\"100.0\",\"150.0\",\"300.0\",\"50.0\",\"40.0\",\"10.0\",\"1300.0\"' 'Exiting, please wait...'" > "$base/stub-load.sh"
  printf '%s\n' '#!/usr/bin/env bash' 'mkdir -p .tmp-tests' 'echo "FAIL T_Slow: frame 9 wrote 0 values" > .tmp-tests/Desktop-harness.log' \
    'echo RING-RED; exit 3' > "$base/stub-red.sh"
  chmod +x "$base"/stub-*.sh
  ring_row() {  # label, branch, plan of the process list, a line the output holds (its start), expected exit, expected looks, one more line
    local out code looks nl=$'\n'; rm -f "$work/looks" "$work/looks.load" "$work/wait.log"; [ -z "$2" ] || on "$2"
    out=$(JOIN_RING_ROOT="${ROOT:-$repo}" JOIN_RING_TESTS="$base/${TESTS:-stub-tests.sh}" JOIN_RING_PROCESSES="$base/stub-ps.sh" \
      JOIN_RING_LOAD="$base/stub-load.sh" JOIN_RING_CPUS=20 CFDW_JOIN_RUN="${JOIN:-}" JOIN_RING_LOG="${WAITLOG:-$work/wait.log}" \
      JOIN_RING_LOOK_SECONDS=0 JOIN_RING_LOOK_LIMIT=3 LOOKS="$work/looks" PLAN="$3" join_ring_step join_ring_main 2>&1); code=$?
    looks=$(cat "$work/looks" 2>/dev/null || echo 0)
    case "$nl$out" in *"$nl$4"*"${7:+$nl$7}"*) [ "$code" -eq "$5" ] && [ "$looks" -eq "$6" ];; *) false;; esac
    result $? "$1" "expected '$4'${7:+ and '$7'}, exit $5, $6 look(s); got '$out', exit $code, $looks look(s)"
  }
  log_row() {  # label, what each line of the log holds after its time, expected lines: reads the log that the last ring_row left
    local lines whole
    whole=$(grep -c '' "$work/wait.log" 2>/dev/null); lines=$(grep -cE "^[0-9-]{10}T[0-9:]{8}Z $2\$" "$work/wait.log" 2>/dev/null)
    [ "${lines:-0}" -eq "$3" ]
    result $? "$1" "expected $3 line(s) '$2'; got ${lines:-0} of ${whole:-0}: $(tail -1 "$work/wait.log" 2>/dev/null)"
  }
  load_row() {  # label, plan of the samples, expected line, expected samples
    local got samples; rm -f "$work/looks.load"
    got=$(LOADPLAN="$2" LOOKS="$work/looks" JOIN_RING_LOAD="$base/stub-load.sh" JOIN_RING_CPUS="${CPUS-20}" join_ring_machine)
    samples=$(cat "$work/looks.load" 2>/dev/null || echo 0)
    [ "$got" = "$3" ] && [ "$samples" -eq "$4" ]
    result $? "$1" "expected '$3' after $4 sample(s); got '$got' after $samples"
  }
  local machine='load=7.70 source=busy-cpus-1s heaviest=b:3.00,dotnet:2.50,a:1.20,Memory_Compression:0.50,c:0.40'
  local restore='RECOVERY 2: when docs/docs-index.js is the one modified file, run git checkout -- docs/docs-index.js'
  load_rows() {
    load_row "a good sample gives the load and the five heaviest" "good" "$machine" 1
    load_row "uneven columns twice, then a good sample: the good one" "uneven uneven good" "$machine" 3
    load_row "a load under zero, then a good sample: the good one" "negative good" "$machine" 2
    load_row "no value, then a good sample: the good one" "blank good" "$machine" 2
    load_row "a load that stays under zero is not recorded" "negative" "load=not recorded" 3
    load_row "a load with no value is not recorded, never 0" "blank" "load=not recorded" 3
    load_row "a load that cannot be read is not recorded, never 0" "broken" "load=not recorded" 3
    load_row "names that fit no value are not recorded, and the load is" "uneven" "load=7.70 source=busy-cpus-1s heaviest=not recorded" 3
    CPUS=none load_row "a machine with no known number of CPUs: the load is not recorded" "good" "load=not recorded" 3
  }
  wait_rows() {
    ring_row "docs-only prints RING-SKIPPED and takes no look" docs-repair "alive" "RING-SKIPPED docs-only:" 0 0
    ring_row "code merge + docs repair, no Desktop harness: the ring" src-repair "gone" "RING-RUN" 0 2
    ring_row "a Desktop harness alive, then gone: the ring" src-repair "alive gone" "RING-RUN" 0 3
    ring_row "a Desktop harness between two looks: the ring waits for two quiet looks" src-repair "gone alive gone" "RING-RUN" 0 4
    log_row "each look writes the time, what it found, the load and the five heaviest" "look=[0-9]+ (quiet|desktop-harness-alive pid=4242,4343) $machine" 4
  }
  refused_rows() {
    ring_row "a Desktop harness alive to the end: refused, no ring, and the way to restore the index" src-repair "alive" \
      "RING-REFUSED desktop-harness-alive pid=4242,4343 " 1 3 "$restore"
    log_row "a refused wait writes one line for each look" "look=[0-9]+ desktop-harness-alive pid=4242,4343 $machine" 3
    TESTS=stub-red.sh ring_row "a red ring says how to restore the index, and keeps its exit" src-repair "gone" "RING-RED" 3 2 "$restore"
    log_row "a red ring writes the check that failed, the load and the five heaviest" "ring-red exit=3 failed=T_Slow $machine" 1
  }
  unreadable_rows() {
    LOADPLAN=broken ring_row "a load that cannot be read does not stop the ring" src-repair "gone" "RING-RUN" 0 2
    WAITLOG="$base" ring_row "a log that cannot be written does not stop the ring" src-repair "gone" "RING-RUN" 0 2
    ring_row "a process list whose command fails: refused, no ring" src-repair "broken" "RING-REFUSED desktop-list-unreadable" 1 1
    ring_row "an empty process list: refused, no ring" src-repair "empty" "RING-REFUSED desktop-list-unreadable" 1 1
    ring_row "a process list with no process: refused, no ring" src-repair "header" "RING-REFUSED desktop-list-unreadable" 1 1
  }

  # Ruling 410 (V-01): the hold is a file of the scratch primary; the start comes from its worktree. The dotnet of these rows
  # is a stub that prints a line and fails: the line shows that run-tests.sh went on, and the kept file that it did not.
  hold_rows() {
    local track="$work/track" hold="$repo/.tmp-cfd/JOIN-HOLD"
    git -C "$repo" worktree add -q --no-checkout --detach "$track" src-repair
    mkdir -p "$repo/.tmp-cfd" "$work/bin"
    for out in "$track" "$repo" "$work/no-git"; do
      mkdir -p "$out/tools"; cp "$here/run-tests.sh" "$here/track-ready.sh" "${BASH_SOURCE[0]}" "$out/tools/"
      echo 'py() { return 1; }' > "$out/tools/py-resolve.sh"; echo 'exit 1' > "$out/tools/runs-root-guard.sh"
    done
    printf '%s\n' '#!/usr/bin/env bash' 'echo "DOTNET join=[${CFDW_JOIN_RUN:-}]"; exit 1' > "$work/bin/dotnet"; chmod +x "$work/bin/dotnet"
    start_row() {  # label, root, value of the join's variable, a line of the output (its start), expected exit, "kept" or "cleared"
      local out code kept=cleared nl=$'\n'; mkdir -p "$2/.tmp-tests"; echo x > "$2/.tmp-tests/earlier.log"
      out=$(PATH="$work/bin:$PATH" CFDW_JOIN_RUN="$3" bash "$2/tools/${START:-run-tests.sh}" 2>&1); code=$?
      [ ! -f "$2/.tmp-tests/earlier.log" ] || kept=kept
      case "$nl$out" in *"$nl$4"*) [ "$code" -eq "$5" ] && [ "$kept" = "$6" ];; *) false;; esac
      result $? "$1" "expected '$4', exit $5, the earlier log $6; got '$out', exit $code, $kept"
    }
    start_row "no hold: a start of run-tests.sh from a worktree goes on" "$track" "" "DOTNET join=[]" 1 cleared
    echo "runner-1 some-branch 2026-12-30T00:00:00Z" > "$hold"
    start_row "a hold of the primary: run-tests.sh in a worktree is refused before it deletes or builds" "$track" "" "RUN-REFUSED join-hold: " 75 kept
    START=track-ready.sh start_row "a hold of the primary: track-ready.sh in a worktree is refused" "$track" "" "RUN-REFUSED join-hold: " 75 kept
    start_row "a hold and an inherited variable: run-tests.sh in a worktree is refused" "$track" 1 "RUN-REFUSED join-hold: " 75 kept
    start_row "a hold: run-tests.sh that nobody authorized is refused in the primary too" "$repo" "" "RUN-REFUSED join-hold: " 75 kept
    start_row "a hold: the join's own run-tests.sh goes on, and hands the variable to no child" "$repo" 1 "DOTNET join=[]" 1 cleared
    start_row "no primary can be named: run-tests.sh is refused" "$work/no-git" "" "RUN-REFUSED join-hold-unreadable: " 75 kept
    JOIN=1 ROOT="$track" ring_row "a hold: the ring in a worktree is refused with no look, and the text names who clears the hold" "" "gone" \
      "RUN-REFUSED join-hold: " 1 0 "HOLD-OWNER runner-1 some-branch 2026-12-30T00:00:00Z"
    ring_row "a hold: a ring that nobody authorized is refused in the primary too" src-repair "gone" "RUN-REFUSED join-hold: " 1 0 "$restore"
    JOIN=1 ring_row "a hold: the join's own ring goes on, with the variable" src-repair "gone" "RING-RUN join=[1]" 0 2
    rm -f "$hold"
    ROOT="$track" ring_row "no hold: the ring in a worktree goes on, without the variable" "" "gone" "RING-RUN join=[]" 0 2
    out=$(TMPDIR="$work/absent" bash "${BASH_SOURCE[0]}" --self-test 2>&1); status=$?
    case "$status $out" in "1 "*"$restore"*) result 0 "a self-test that fails says how to restore the index";;
      *) result 1 "a self-test that fails says how to restore the index" "expected exit 1 and '$restore'; got exit $status, '$out'";; esac
  }
  hosted_rows() {  # a join on a hosted run: the steps are stubs that write their name
    local out code said label wanted kept="$repo/.tmp-readiness"
    said="$work/said"; mkdir -p "$kept" "$repo/.tmp-tests"
    join_ring_may_start() { :; }; join_ring_wait_for_desktop() { :; }; join_ring_decide() { echo "$DECIDE"; }
    join_ring_hosted_judge() { echo "judge $1" >> "$said"; printf '%s' "${NOTES:-}"; [ "${RED:-}" != judge ]; }
    join_ring_build() { echo build >> "$said"; [ "${RED:-}" != build ]; }
    join_ring_laptop() { echo "laptop join=[${CFDW_JOIN_RUN:-}]" >> "$said"; [ "${RED:-}" != laptop ]; }
    join_ring_remind() { echo remind >> "$said"; }
    join_ring_build_desktop() { echo build-desktop >> "$said"; [ "$RED" != no-desktop ]; }
    join_ring_desktop_owed() { case "${RED:-}" in owed|whole|no-desktop) return 3;; record) return 1;; esac; }
    join_ring_desktop_whole() { echo whole >> "$said"; [ "$RED" != whole ]; }
    join_ring_sleep() { echo "sleep $1" >> "$said"; }
    JOIN_RING_ROOT="$repo"; JOIN_RING_TESTS="$work/tests"; printf '%s\n' '#!/usr/bin/env bash' "echo \"tests gpu=[\${CFD_REQUIRE_GPU:-}] hosted=[\${CFD_HOSTED_RUN:-}]\" >> '$said'" \
      "printf '%s\\n' 'FIGURES A 1; 2; 3' 'FIGURES made 9' 'MEASURE plan held-drag 9; canvas 1' 'PASS A' > '$repo/.tmp-tests/Desktop-harness.log'" > "$JOIN_RING_TESTS"; chmod +x "$JOIN_RING_TESTS"
    while IFS='|' read -r label DECIDE run RED code wanted; do
      : > "$said"; echo old > "$kept/laptop-figures.txt"; echo old > "$kept/hosted-run.txt"
      out=$(CFDW_HOSTED_RUN="$run"; CFDW_JOIN_RUN=1; CFDW_QUIET_SINCE=unknown; export CFD_HOSTED_RUN=1; unset CFD_REQUIRE_GPU; join_ring_main 2>&1); got=$?
      echo "figures=[$(paste -sd+ "$kept/laptop-figures.txt" 2>/dev/null)] run=[$(cat "$kept/hosted-run.txt" 2>/dev/null)]" >> "$said"
      if [ "$got" -eq "$code" ] && [ "$(tr '\n' ' ' < "$said")" = "$wanted " ]; then result 0 "$label"
      else result 1 "$label" "expected exit $code and '$wanted', got exit $got and '$(tr '\n' ' ' < "$said")'"; fi
    done <<< "no hosted run: the whole ring, on the real GPU, no check left out|run x|||0|remind tests gpu=[1] hosted=[] figures=[FIGURES A 1; 2; 3+MEASURE plan held-drag 9] run=[]
a hosted run that stands: the laptop's checks alone|run x|77||0|remind judge 77 build sleep 60 laptop join=[] figures=[] run=[77]
a refused hosted run is a red, and nothing runs|run x|77|judge|1|remind judge 77 figures=[] run=[]
a red build|run x|77|build|1|remind judge 77 build figures=[] run=[77]
a red check of the laptop|run x|77|laptop|1|remind judge 77 build sleep 60 laptop join=[] figures=[] run=[77]
a last daily Desktop run that was red: the whole harness here too|run x|77|owed|0|remind judge 77 build sleep 60 laptop join=[] whole figures=[] run=[77]
and when it is red here the join stops|run x|77|whole|1|remind judge 77 build sleep 60 laptop join=[] whole figures=[] run=[77]
a daily record that cannot be read|run x|77|record|1|remind judge 77 build sleep 60 laptop join=[] figures=[] run=[77]
a docs-only join takes no figure and no run id of an earlier one|skip docs/a.md|77||0|figures=[] run=[]
a docs-only join after a red daily Desktop run: the whole harness here|skip docs/a.md|77|owed|0|build-desktop whole figures=[] run=[]
and when it is red here that join stops too|skip docs/a.md||whole|1|build-desktop whole figures=[] run=[]
a docs-only join, and its build is red|skip docs/a.md||no-desktop|1|build-desktop figures=[] run=[]
a docs-only join, and the daily record cannot be read|skip docs/a.md||record|1|figures=[] run=[]"
    # What the join took by name goes into its audit entry: of this commit and this run alone, each thing once.
    local head; git -C "$repo" symbolic-ref HEAD "$(git -C "$repo" for-each-ref --count=1 --format='%(refname)' refs/heads)"   # a branch of the planted histories
    head=$(git -C "$repo" rev-parse HEAD)
    printf '%s\n' "$head 77 a --x" "0000 77 old" "$head 78 of another run" "$head 77 b" "$head 77 a --x" > "$kept/hosted-took.txt"
    for DECIDE in "run x" "skip docs/a.md"; do
      RED="" CFDW_HOSTED_RUN=77 join_ring_main > /dev/null 2>&1
      wanted="77, which showed 2 thing(s) that did not run here: a --x; b"
      [ "$(cat "$kept/hosted-run.txt")" = "$wanted" ]; result $? "the things that were taken are named ($DECIDE)" "expected '$wanted', got '$(cat "$kept/hosted-run.txt")'"
    done
    NOTES=$'HOSTED-NOTE attempt 1 was not green: b failure\r\nHOSTED-NOTE SLOW --a 130 s\nHOSTED-RUN 77 x\n'; rm -f "$kept/hosted-took.txt"
    DECIDE="run x" RED="" CFDW_HOSTED_RUN=77 join_ring_main > /dev/null 2>&1; NOTES=""
    wanted="77. Of that run: attempt 1 was not green: b failure; SLOW --a 130 s"
    [ "$(cat "$kept/hosted-run.txt")" = "$wanted" ]; result $? "a red attempt before, and the slow suites, are named" "expected '$wanted', got '$(cat "$kept/hosted-run.txt")'"
    # The quiet before the timed checks: what has passed since no step of an author starts any more counts.
    while IFS='|' read -r label since wanted; do
      : > "$said"; CFDW_QUIET_SINCE="$since" join_ring_settle > /dev/null; got=$(paste -sd' ' "$said")
      case "$got" in $wanted) result 0 "$label";; *) result 1 "$label" "expected '$wanted', got '$got'";; esac
    done <<< "quiet since 20 s: the rest of the minute|$(($(date +%s) - 20))|sleep [34]?
quiet since two minutes: no wait|$(($(date +%s) - 120))|
a time that is no number: the whole minute|soon|sleep 60
a time to come: the whole minute|$(($(date +%s) + 900))|sleep 60
nobody said since when: no wait||"
  }
  # Each group with the number of its rows: a row that does not run is a red, and so is a line that no row wrote.
  local plan="path_rows:13 range_rows:5 load_rows:9 wait_rows:5 refused_rows:4 unreadable_rows:5 hold_rows:12 hosted_rows:21"
  for name in $plan; do group "${name%:*}"; done
  wait
  out=$(cat "$base"/*_rows/out)
  for name in $plan; do
    wanted=${name#*:}; name=${name%:*}; total=$((total + wanted))
    got=$(grep -c '^SELFTEST ' "$base/$name/out"); fails=$((fails + $(grep -c '^SELFTEST FAIL ' "$base/$name/out")))
    status=$(sed -n 's/^GROUP-END //p' "$base/$name/out"); other=$(grep -cv -e '^SELFTEST ' -e '^GROUP-END ' "$base/$name/out")
    if [ "$got" -ne "$wanted" ] || [ "$status" != 0 ] || [ "$other" -ne 0 ]; then
      out="$out"$'\n'"SELFTEST FAIL group $name: $got of $wanted rows, exit ${status:-none}, $other line(s) that are no row"
      fails=$((fails + 1))
    fi
  done
  rm -rf "$dir"
  # The reds come last, because the join prints the last eight lines of a step.
  printf '%s\n' "$out" | grep '^SELFTEST PASS '
  printf '%s\n' "$out" | grep -v -e '^SELFTEST PASS ' -e '^GROUP-END '
  echo "SELFTEST $total rows, $fails red"
  [ "$fails" -eq 0 ]
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  if [ "${1:-}" = "--self-test" ]; then join_ring_step join_ring_self_test; exit $?; fi
  join_ring_step join_ring_main; exit $?
fi
