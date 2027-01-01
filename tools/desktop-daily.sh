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
. "$here/readiness-ring.sh"
. "$here/py-resolve.sh"

# exe. Prints the 40-hex commit embedded in the Release Desktop assemblies beside exe (MSBuild SourceRevisionId in
# VS_VERSIONINFO ProductVersion), after verifying InternalName and commit agreement across every CfdWorkbench.*.dll.
daily_exe_commit() {
  local dir
  dir="$(dirname "$1")"
  PY_RESOLVE_MODE=--check py -c '
import pathlib, re, sys
bin_dir = pathlib.Path(sys.argv[1])
def field(data, key):
    sfi = data.find(b"\x01\x00" + "StringFileInfo".encode("utf-16-le") + b"\x00\x00")
    if sfi < 0:
        return None
    pat = b"\x01\x00" + key.encode("utf-16-le") + b"\x00\x00"
    pos = data.find(pat, sfi)
    if pos < 0:
        return None
    pos += len(pat)
    if len(key) % 2 == 1 and data[pos:pos+2] == b"\x00\x00":
        pos += 2
    end = pos
    while end + 1 < len(data) and data[end:end+2] != b"\x00\x00":
        end += 2
    return data[pos:end].decode("utf-16-le", "replace")
for name in ("CfdWorkbench.Desktop.Tests.dll", "CfdWorkbench.Desktop.dll"):
    if not (bin_dir / name).is_file():
        print(f"foreign Desktop test build: missing {name}")
        raise SystemExit(1)
commits = {}
for dll in sorted(bin_dir.glob("CfdWorkbench.*.dll")):
    raw = dll.read_bytes()
    internal = field(raw, "InternalName")
    if internal != dll.name:
        print(f"foreign Desktop test build: {dll.name} has InternalName {internal!r}")
        raise SystemExit(1)
    ver = field(raw, "ProductVersion") or ""
    match = re.fullmatch(r"[0-9]+(?:\.[0-9]+)*(?:-[0-9A-Za-z.-]+)?\+([0-9a-f]{40})", ver)
    if not match:
        print(f"foreign Desktop test build: {dll.name} ProductVersion {ver!r} names no commit")
        raise SystemExit(1)
    commits[dll.name] = match.group(1)
unique = sorted(set(commits.values()))
if len(unique) != 1:
    detail = ", ".join(f"{name}={sha[:12]}" for name, sha in commits.items())
    print(f"mixed Desktop test build: {detail}")
    raise SystemExit(1)
print(unique[0])
' "$dir"
}

daily_run() {  # repo
  local root="$1" primary head exe stale dirty built log rc=0 passed failed
  primary=$(join_ring_primary "$root") || { echo "DAILY-FAIL git cannot name the primary checkout"; return 1; }
  head=$(git -C "$root" rev-parse --verify -q HEAD 2>/dev/null) || { echo "DAILY-FAIL git cannot name HEAD"; return 1; }
  case "$head" in
    *[!0-9a-f]*|"") echo "DAILY-FAIL git HEAD is not a commit sha: $head"; return 1;;
  esac
  [ "${#head}" -eq 40 ] || { echo "DAILY-FAIL git HEAD is not a 40-hex commit sha: $head"; return 1; }
  exe="$root/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests"
  [ -f "$exe.exe" ] && exe="$exe.exe"
  [ -f "$exe" ] || { echo "DAILY-FAIL no Release Desktop test exe"; return 1; }
  stale=$(readiness_stale_input "$root" "$exe" Desktop)
  if [ -n "$stale" ]; then
    echo "DAILY-FAIL the Desktop test exe is older than HEAD's build input $stale; rebuild Release first"; return 1
  fi
  if ! dirty=$(git -C "$root" status --porcelain --untracked-files=normal -- \
      src tests/CfdWorkbench.Desktop.Tests tests/Shared tests/HarnessTests.cs tests/Directory.Build.props \
      global.json Directory.Build.props Directory.Packages.props \
      ':(exclude)*/bin/*' ':(exclude)*/obj/*' ':(exclude)*.md' 2>/dev/null); then
    echo "DAILY-FAIL git cannot check working tree state"; return 1
  fi
  if [ -n "$dirty" ]; then
    echo "DAILY-FAIL uncommitted build input ($(printf '%s\n' "$dirty" | head -1)); commit and rebuild Release first"; return 1
  fi
  if ! built=$(daily_exe_commit "$exe"); then
    echo "DAILY-FAIL $built"; return 1
  fi
  if ! git -C "$root" cat-file -e "${built}^{commit}" 2>/dev/null; then
    echo "DAILY-FAIL foreign Desktop test build: commit ${built:0:12} is not in this repository"; return 1
  fi
  if [ "$built" != "$head" ]; then
    echo "DAILY-FAIL old Desktop test build: built for ${built:0:12}, checkout is at ${head:0:12}; rebuild Release first"; return 1
  fi
  mkdir -p "$primary/.tmp-readiness"; log="$primary/.tmp-readiness/desktop-daily.log"
  unset CFD_TEST_ONLY CFD_HOSTED_RUN CFD_TEST_CHILD_WRAPPER CFDW_JOIN_RUN
  export CFD_DESKTOP_SLOTS_BASELINE=$(( $(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2) / 2 ))
  (cd "$root" && "$exe" --harness) < /dev/null > "$log" 2>&1 || rc=$?
  passed=$(grep -c '^PASS ' "$log" || true)
  failed=$(grep -c '^FAIL ' "$log" || true)
  if [ "$rc" -eq 0 ] && [ "$passed" -eq 0 ]; then
    echo "DAILY-FAIL Desktop harness exited 0 with zero PASS lines; nothing recorded"; return 1
  fi
  printf '%s\t%s\t%s\t%s\t%s\n' "$(date +%FT%T%z)" "$built" "$rc" "$passed" "$failed" \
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
      case "$commit" in
        *[!0-9a-f]*|"") continue;;
      esac
      [ "${#commit}" -eq 40 ] || continue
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
  PY_RESOLVE_MODE=--check py_resolve || { echo "SELFTEST FAIL pinned Python is not available"; return 1; }
  local dir repo fails=0 rows=0 out first second third head_now bin exe tsv rc before after tab=$'\t'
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
  commit 2030-01-02 "chore(join): two"; second=$(git -C "$repo" rev-parse HEAD); row "a later join of that day" "MISSING"
  commit 2030-01-03 "chore(join): today"; third=$(git -C "$repo" rev-parse HEAD); printf 't\t%s\t0\t9\t0\n' "$third" >> "$repo/.tmp-readiness/desktop-daily.tsv"
  row "a run that holds a later commit" "2030-01-02 has its whole Desktop run"

  # FR-367: daily_run checks that the built program belongs to HEAD and records the commit whose build ran.
  mkdir -p "$repo/src" "$repo/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
  echo 'class A {}' > "$repo/src/A.cs"
  git -C "$repo" add src/A.cs; GIT_COMMITTER_DATE="2030-01-03T12:05:00" git -C "$repo" commit -q -m "add source"
  head_now=$(git -C "$repo" rev-parse HEAD)
  touch -t 200001010000 "$repo/src/A.cs"
  bin="$repo/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0"
  exe="$bin/CfdWorkbench.Desktop.Tests"
  tsv="$repo/.tmp-readiness/desktop-daily.tsv"
  plant_dlls() {  # test_internal, test_ver, desktop_internal, desktop_ver
    PY_RESOLVE_MODE=--check py -c '
import pathlib, sys
def make(internal, ver):
    s = b"\x01\x00" + "StringFileInfo".encode("utf-16-le") + b"\x00\x00"
    if internal is not None:
        s += b"\x01\x00" + "InternalName".encode("utf-16-le") + b"\x00\x00" + internal.encode("utf-16-le") + b"\x00\x00"
    if ver is not None:
        s += b"\x01\x00" + "ProductVersion".encode("utf-16-le") + b"\x00\x00" + ver.encode("utf-16-le") + b"\x00\x00"
    return s
d = pathlib.Path(sys.argv[1])
(d / "CfdWorkbench.Desktop.Tests.dll").write_bytes(make(sys.argv[2], sys.argv[3]))
(d / "CfdWorkbench.Desktop.dll").write_bytes(make(sys.argv[4], sys.argv[5]))
' "$bin" "$1" "$2" "$3" "$4"
  }
  plant_exe() {  # body line(s)
    printf '%s\n' '#!/usr/bin/env bash' 'touch "$(dirname "$0")/started"' "$@" > "$exe"
    chmod +x "$exe"
  }
  run_refused() {  # label, wanted text
    rm -f "$bin/started"; before=$(wc -l < "$tsv" 2>/dev/null || echo 0)
    out=$(daily_run "$repo" 2>&1); rc=$?; after=$(wc -l < "$tsv" 2>/dev/null || echo 0); rows=$((rows + 1))
    if [ "$rc" -ne 0 ] && [ "$before" -eq "$after" ] && [ ! -f "$bin/started" ] && printf '%s\n' "$out" | grep -qF -e "$2"; then
      echo "SELFTEST PASS $1"
    else
      echo "SELFTEST FAIL $1: rc=$rc lines $before->$after started=$(test -f "$bin/started" && echo yes || echo no) out=$(printf '%s' "$out" | tr '\n' ' ')"
      fails=$((fails + 1))
    fi
  }

  # 1. Old build (compiled for an earlier commit, newer mtime than source).
  plant_exe 'echo "PASS A"'
  plant_dlls "CfdWorkbench.Desktop.Tests.dll" "1.0.0+$first" "CfdWorkbench.Desktop.dll" "1.0.0+$first"
  run_refused "old build (earlier commit) is red, never starts, writes no record" "DAILY-FAIL old Desktop test build"

  # 2. Foreign program: commit not in this repo.
  plant_dlls "CfdWorkbench.Desktop.Tests.dll" "1.0.0+deadbeefdeadbeefdeadbeefdeadbeefdeadbeef" "CfdWorkbench.Desktop.dll" "1.0.0+deadbeefdeadbeefdeadbeefdeadbeefdeadbeef"
  run_refused "foreign build (commit not in repo) is red, never starts, writes no record" "DAILY-FAIL foreign Desktop test build"

  # 3. Foreign program: wrong InternalName.
  plant_dlls "CfdWorkbench.Core.Tests.dll" "1.0.0+$head_now" "CfdWorkbench.Desktop.dll" "1.0.0+$head_now"
  run_refused "foreign build (wrong InternalName) is red, never starts, writes no record" "DAILY-FAIL foreign Desktop test build"

  # 4. Foreign program: ProductVersion names no commit.
  plant_dlls "CfdWorkbench.Desktop.Tests.dll" "1.0.0" "CfdWorkbench.Desktop.dll" "1.0.0"
  run_refused "foreign build (no commit in ProductVersion) is red, never starts, writes no record" "DAILY-FAIL foreign Desktop test build"

  # 5. Foreign program: missing Desktop test dll.
  rm -f "$bin/CfdWorkbench.Desktop.Tests.dll"
  run_refused "foreign build (missing dll) is red, never starts, writes no record" "DAILY-FAIL foreign Desktop test build: missing"

  # 6. Mixed build: Desktop.Tests at HEAD, Desktop product dll at earlier commit.
  plant_dlls "CfdWorkbench.Desktop.Tests.dll" "1.0.0+$head_now" "CfdWorkbench.Desktop.dll" "1.0.0+$first"
  run_refused "mixed build (stale product dll) is red, never starts, writes no record" "DAILY-FAIL mixed Desktop test build"

  # 7. Stale build: source file newer than build outputs.
  plant_dlls "CfdWorkbench.Desktop.Tests.dll" "1.0.0+$head_now" "CfdWorkbench.Desktop.dll" "1.0.0+$head_now"
  touch -t 203001010000 "$repo/src/A.cs"
  run_refused "stale build (newer source input) is red, never starts, writes no record" "older than HEAD's build input src/A.cs"
  touch -t 200001010000 "$repo/src/A.cs"

  # 8. Dirty working tree in build input.
  echo 'class A { int x; }' > "$repo/src/A.cs"; touch -t 200001010000 "$repo/src/A.cs"
  run_refused "dirty build input is red, never starts, writes no record" "DAILY-FAIL uncommitted build input"
  git -C "$repo" checkout -q -- src/A.cs; touch -t 200001010000 "$repo/src/A.cs"

  # 9. Silent exit (0 with zero PASS lines) writes no record.
  plant_exe 'exit 0'
  before=$(wc -l < "$tsv" 2>/dev/null || echo 0)
  out=$(daily_run "$repo" 2>&1); rc=$?; after=$(wc -l < "$tsv" 2>/dev/null || echo 0); rows=$((rows + 1))
  if [ "$rc" -ne 0 ] && [ "$before" -eq "$after" ] && printf '%s\n' "$out" | grep -qF -e "zero PASS lines"; then
    echo "SELFTEST PASS silent exit (zero PASS) is red and writes no record"
  else
    echo "SELFTEST FAIL silent exit (zero PASS) is red and writes no record: rc=$rc lines $before->$after out=$(printf '%s' "$out" | tr '\n' ' ')"
    fails=$((fails + 1))
  fi

  # 10. Current clean build of HEAD runs and records HEAD.
  rm -f "$tsv"
  plant_exe 'echo "PASS A"' 'echo "PASS B"'
  out=$(daily_run "$repo" 2>&1); rc=$?; rows=$((rows + 1))
  if [ "$rc" -eq 0 ] && grep -qE "^[^${tab}]+${tab}${head_now}${tab}0${tab}2${tab}0\$" "$tsv" 2>/dev/null; then
    echo "SELFTEST PASS current build of HEAD runs and records HEAD"
  else
    echo "SELFTEST FAIL current build of HEAD runs and records HEAD: rc=$rc tsv=$(cat "$tsv" 2>/dev/null) out=$(printf '%s' "$out" | tr '\n' ' ')"
    fails=$((fails + 1))
  fi

  # 11. If HEAD advances while the harness runs, the record still names the commit whose build ran.
  rm -f "$tsv"
  plant_exe 'GIT_COMMITTER_DATE="2030-01-03T12:10:00" git commit -q --allow-empty -m "moved mid-run"' 'echo "PASS A"'
  out=$(daily_run "$repo" 2>&1); rc=$?; rows=$((rows + 1))
  if [ "$rc" -eq 0 ] && [ "$(git -C "$repo" rev-parse HEAD)" != "$head_now" ] && grep -qE "^[^${tab}]+${tab}${head_now}${tab}0${tab}1${tab}0\$" "$tsv" 2>/dev/null; then
    echo "SELFTEST PASS HEAD advancing mid-run still records the commit whose build ran"
  else
    echo "SELFTEST FAIL HEAD advancing mid-run still records the commit whose build ran: rc=$rc head=$(git -C "$repo" rev-parse HEAD) want=$head_now tsv=$(cat "$tsv" 2>/dev/null)"
    fails=$((fails + 1))
  fi

  rm -rf "$dir"
  if [ "$rows" -ne 18 ]; then echo "SELFTEST FAIL $rows of 18 rows ran"; fails=$((fails + 1)); fi
  echo "SELFTEST $rows rows, $fails red"
  [ "$fails" -eq 0 ]
}

case "${1:-}" in
  --self-test) daily_self_test;;
  --remind) daily_remind "$(cd "$here/.." && pwd -P)" "$(date +%F)";;
  "") daily_run "$(cd "$here/.." && pwd -P)";;
  *) echo "usage: desktop-daily.sh [--remind|--self-test]"; exit 64;;
esac
