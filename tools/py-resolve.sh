#!/usr/bin/env bash
# One Python resolver for the bash tools (WFX item 1; Ruling 327 D3). It resolves the pinned interpreter
# (.python-version) through tools/ensure-python.sh, which finds it by its own version (a command name is not proof: on
# Windows `python3` is the Microsoft Store alias, which prints "Python was not found" and exits 9009) and installs it
# when it is missing. An older or newer Python on PATH is not used: the gates run what CI runs.
#
#   . tools/py-resolve.sh; py -c 'print(1)'      py runs the pinned interpreter; exit 127 + message if it cannot be had
#   tools/py-resolve.sh --self-test              fake interpreters on PATH (cost: under 2 s)
# Bash 3.2-safe. The resolved choice is cached in PY_RESOLVED (a string, split on purpose: "py -3.15" is two words).

_py_resolve_here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"

py_resolve() {
  [ -n "${PY_RESOLVED:-}" ] && return 0
  local found
  found="$(bash "$_py_resolve_here/ensure-python.sh" ${PY_RESOLVE_MODE:-})" || return 1
  [ -n "$found" ] || return 1
  PY_RESOLVED="$found"
}

py() {
  if ! py_resolve; then echo "py-resolve: the pinned Python ($(cat "$_py_resolve_here/../.python-version" 2>/dev/null)) is not available; see tools/ensure-python.sh" >&2; return 127; fi
  # shellcheck disable=SC2086
  command $PY_RESOLVED "$@"
}

py_resolve_self_test() {
  local dir fails=0 total=0 got pinned
  pinned="$(tr -d ' \r\n' < "$_py_resolve_here/../.python-version")"
  dir=$(mktemp -d "${TMPDIR:-/tmp}/py-resolve-test.XXXXXX")
  # fake <name> <version>: a script that answers the version probe like an interpreter of that version
  fake() { printf '#!/bin/sh\necho %s\n' "$2" > "$dir/$1"; chmod +x "$dir/$1"; }
  expect() {  # label, expected choice
    total=$((total + 1))
    if [ "$got" = "$2" ]; then echo "SELFTEST PASS $1"; else echo "SELFTEST FAIL $1: expected '$2', got '$got'"; fails=$((fails + 1)); fi
  }
  # --check: never install from a self-test
  choose() { got=$(PY_RESOLVED="" PY_RESOLVE_MODE=--check LOCALAPPDATA="" PATH="$dir:/usr/bin:/bin" bash -c ". '$_py_resolve_here/py-resolve.sh'; py_resolve && echo \"\$PY_RESOLVED\"" 2>/dev/null || echo none); }

  fake python "3.12.3"; fake python3 "3.12.3"
  choose; expect "an older python and python3 are not the pin" "none"
  fake python3 "$pinned"
  choose; expect "the pinned python3 is chosen by its version" "python3"
  fake python "$pinned"
  choose; expect "the pinned python wins first" "python"
  # the callers must use py, never a bare python3 command (comment lines excluded)
  got=$(grep -hE '^[^#]*python3 ' "$_py_resolve_here/run-tests.sh" "$_py_resolve_here/join-ring.sh" "$_py_resolve_here/track-ready.sh" | grep -vc 'py-resolve' || true)
  expect "run-tests.sh, join-ring.sh and track-ready.sh call no bare python3" "0"
  rm -rf "$dir"
  echo "SELFTEST $((total - fails))/$total cases"
  [ "$fails" -eq 0 ]
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  if [ "${1:-}" = "--self-test" ]; then py_resolve_self_test; exit $?; fi
  echo "usage: . tools/py-resolve.sh   or   tools/py-resolve.sh --self-test" >&2; exit 2
fi
