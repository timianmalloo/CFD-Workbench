#!/usr/bin/env bash
# Pre-flight for a Codex read (no model call): which tools start inside the sandbox?
# Usage: preflight.sh <worktree> [read-only|workspace-write] [rounds]
# Exit 0 = the cmd.exe route works every time; the Git Bash lines are informational (expected: fail).
set -u
here="$(cd "$(dirname "$0")" && pwd)"
cd "${1:?worktree}" 2>/dev/null || { echo "the worktree cannot be opened"; exit 2; }
mode="${2:-read-only}"; rounds="${3:-1}"; bad=0
t() { # label, required, exe, args
  local label="$1" req="$2" ok=0 out rc; shift 2
  for _ in $(seq "$rounds"); do
    out="$(bash "$here/sbx.sh" "$mode" "$@")"; rc=$?
    # a fatal MSYS exit is 256, which a POSIX shell sees as 0: judge the text, not only the code
    [ "$rc" = 0 ] && [ -n "$out" ] && ! grep -q "fatal error" <<< "$out" && ok=$((ok+1))
  done
  echo "$label: $ok/$rounds ok; last rc=$rc; $(echo "$out" | head -1 | sed -E 's/.*fatal error - //' | cut -c1-90)"
  [ "$req" = 1 ] && [ "$ok" != "$rounds" ] && bad=1
}
t "cmd git rev-parse" 1 cmd.exe /c "git rev-parse --abbrev-ref HEAD"
t "cmd git log"       1 cmd.exe /c "git log --oneline -1"
t "cmd git diff"      1 cmd.exe /c "git diff --stat HEAD~1..HEAD"
t "cmd dir"           1 cmd.exe /c "dir /b docs"
t "cmd findstr"       1 cmd.exe /c "findstr /n /c:Tests AGENTS.md"
t "cmd ls (MSYS)"     0 cmd.exe /c "ls docs"
t "Git Bash"          0 'C:\Program Files\Git\usr\bin\bash.exe' -c "echo BASH_OK"
echo "preflight $([ $bad = 0 ] && echo PASS || echo FAIL)"
exit $bad
