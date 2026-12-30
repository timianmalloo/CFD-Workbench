#!/usr/bin/env bash
# track-ready.sh - the guards the join runs that a track's targeted evidence keeps missing (defect class
# JOIN-ONLY-GUARD: SelfLaunchTests cwd and temp scans, verify-portable-text-io, the Desktop startup self-checks).
# A track runs this in its own worktree before it reports "ready", and quotes the last line. It is not the ring:
# the full run-tests.sh stays the coordinator's, in a quiet window.
# Usage: bash tools/track-ready.sh [log-dir]   (default: $TMP or /tmp; never .tmp-tests/)
# Exit 75: a join holds the machine (the row is in tools/join-ring.sh --self-test).
set -uo pipefail
cd "$(dirname "$0")/.."
. tools/join-ring.sh
join_ring_may_start "$PWD" || exit 75
LOG_DIR="${1:-${TMP:-/tmp}}"
mkdir -p "$LOG_DIR"
fail=0
step() {
  local name="$1"; shift
  local log="$LOG_DIR/track-ready-$name.log"
  if "$@" > "$log" 2>&1; then
    echo "ok    $name"
  else
    echo "FAIL  $name (log: $log)"
    fail=1
  fi
}
# The pinned Python (Ruling 327 D3): the gates run what CI runs. ensure-python.sh installs it when it is missing.
if ! py="$(bash tools/ensure-python.sh)"; then echo "TRACK-READY FAIL $(git rev-parse --short HEAD) (no pinned Python)"; exit 1; fi
step build dotnet build CFDWorkbench.slnx -c Release -v q -nologo
step desktop-startup tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe --harness --theme-evidence
step check-docs $py tools/check-docs.py
step xaml-token-lint $py docs/ai-forward-pack/scripts/xaml-token-lint.py --root . src/CfdWorkbench.Desktop
step event-subscribers $py tools/check-event-subscribers.py
step verify-gates $py docs/ai-forward-pack/scripts/run-verify-gates.py --skip verify-application-core.py verify-application-adapters.py
if [ "$fail" -eq 0 ]; then
  echo "TRACK-READY ok $(git rev-parse --short HEAD)"
else
  echo "TRACK-READY FAIL $(git rev-parse --short HEAD)"
fi
exit "$fail"
