#!/usr/bin/env bash
# Runs one command in the Codex sandbox with NO model call; the mode is forced because a user config may name no sandbox.
# Usage: sbx.sh <read-only|workspace-write> <exe> [args...]     Output is redacted. Exit code is the sandboxed command's.
set -uo pipefail
mode="${1:?mode}"; shift
case "$mode" in read-only|workspace-write) ;; *) echo "refused mode"; exit 2 ;; esac
redact='s/S-1-[0-9-]{12,}/[SID omitted]/gI'
for name in "${USERNAME:-}" "$(basename "${HOME:-}")" "${COMPUTERNAME:-}"; do  # read at run time, never written here
  [ -n "$name" ] && redact+="; s/$(printf '%s' "$name" | sed -E 's/[][\/.^$*+?(){}|]/\\&/g')/NAME/gI"
done
MSYS2_ARG_CONV_EXCL='*' codex sandbox -c "sandbox_mode=\"$mode\"" -- "$@" 2>&1 < /dev/null | sed -E "$redact"
exit "${PIPESTATUS[0]}"
