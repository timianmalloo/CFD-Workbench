#!/usr/bin/env bash
# Set up a fresh clone once: the coordination floor, the merge drivers, and the tracked hooks (tools/hooks).
#   bash tools/setup-clone.sh             run it again at any time; each step is idempotent
# The hooks folder is an absolute path to the PRIMARY checkout: every worktree, one on an old branch too, then runs the hooks
# of main. `coord install` writes into the hook folder that git uses, so core.hooksPath is off while it runs.
# Bash 3.2-safe.
set -eu
primary="$(dirname "$(git -C "$(dirname "$0")" rev-parse --path-format=absolute --git-common-dir)")"
[ -f "$primary/tools/hooks/pre-push" ] || { echo "setup-clone: $primary has no tools/hooks/pre-push: bring its checkout to main first" >&2; exit 1; }
cd "$primary"
. tools/py-resolve.sh
git config --unset core.hooksPath || true
status=0
py docs/ai-forward-pack/scripts/coord-core.py install || status=$?
git config core.hooksPath "$primary/tools/hooks"
[ "$status" -eq 0 ] || { echo "setup-clone: coord install ended with exit $status; the hooks are on" >&2; exit "$status"; }
bash tools/install-merge-drivers.sh
py tools/check-push-range.py --check-active
