#!/usr/bin/env bash
# ensure-python.sh - find the pinned Python (Ruling 327 D3), and install it when it is missing.
#
# The pin is .python-version at the repo root. CI's setup-python reads the same file (python-version-file), so CI and
# the local gates run one interpreter: a stdlib API the pin lacks fails locally first (FR-061).
#
#   bash tools/ensure-python.sh              print the pinned interpreter's command; install it first if it is missing
#   bash tools/ensure-python.sh --check      print it, or exit 1 with the remedy; never installs
#   bash tools/ensure-python.sh --dry-run    say what an install would download and run; change nothing
#   bash tools/ensure-python.sh --self-test  the pin, the hash table and the finder, with fake interpreters (under 2 s)
#
# Install (Windows x64 and ARM64, the product's targets): python.org's per-user installer for the pinned version. The
# script refuses a download whose SHA-256 differs from the table below (python.org's published sums, API v2
# release_file). The installer runs quietly, per user (no administrator), and puts the new Python first on the user
# PATH, so a new shell's `python` is the pin. On another OS the script names the remedy and exits 1.
# Bash 3.2-safe.
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"

# The installers' SHA-256, from https://www.python.org/api/v2/downloads/release_file/?release=1175 (Python 3.15.3,
# released 2026-12-08). A pin bump changes .python-version and this table together; the self-test fails otherwise.
hash_version="3.15.3"
hash_arm64="c548555f41f8d11653672c2e9be38a29bbb1d66cead70e80c4c8a38da5b8b5fc"
hash_amd64="fe13ff24929b14629d05df373260205465162c847e940ecd00afe7a30b182403"

pin() { tr -d ' \r\n' < "$root/.python-version"; }

# The interpreter's own version, or nothing. A command name is not proof (the Store alias prints and exits 9009).
version_of() {
  # shellcheck disable=SC2086 # "py -3.15" is two words on purpose
  command $1 -c 'import sys; print("%d.%d.%d" % sys.version_info[:3])' 2>/dev/null | tr -d '\r'
}

# The first candidate whose version is exactly the pin.
find_pinned() {
  local want="$1" minor c
  minor="${want%.*}"
  local local_app="${LOCALAPPDATA:-}"
  local -a candidates=("python" "python3" "python$minor" "py -$minor")
  if [ -n "$local_app" ]; then
    local base
    base="$(cygpath -u "$local_app" 2>/dev/null || echo "$local_app")/Programs/Python/Python${minor/./}"
    candidates+=("$base-arm64/python.exe" "$base/python.exe")
  fi
  for c in "${candidates[@]}"; do
    if [ "$(version_of "$c")" = "$want" ]; then echo "$c"; return 0; fi
  done
  return 1
}

arch() {
  case "${PROCESSOR_IDENTIFIER:-}" in
    ARM*) echo arm64 ;;   # Git Bash runs x64-emulated on ARM64 Windows, so PROCESSOR_ARCHITECTURE says AMD64
    "") case "$(uname -m)" in aarch64|arm64) echo arm64 ;; *) echo amd64 ;; esac ;;
    *) echo amd64 ;;
  esac
}

is_windows() { case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) return 0 ;; *) return 1 ;; esac; }

sha256_of() { sha256sum "$1" | cut -d' ' -f1; }

install_pinned() {
  local want="$1" dry="$2" a expected url dir exe got
  if ! is_windows; then
    echo "ensure-python: Python $want is missing, and this script installs only on Windows (the product's targets)." >&2
    echo "  remedy: install Python $want (CI: actions/setup-python with python-version-file: .python-version)" >&2
    return 1
  fi
  if [ "$want" != "$hash_version" ]; then
    echo "ensure-python: .python-version says $want but the hash table is for $hash_version; update both together." >&2
    return 1
  fi
  a="$(arch)"
  if [ "$a" = arm64 ]; then expected="$hash_arm64"; else expected="$hash_amd64"; fi
  url="https://www.python.org/ftp/python/$want/python-$want-$a.exe"
  if [ "$dry" = 1 ]; then
    echo "would download $url"
    echo "would require sha256 $expected"
    echo "would run: python-$want-$a.exe /quiet InstallAllUsers=0 PrependPath=1 Include_launcher=0 Include_test=0 Shortcuts=0"
    return 0
  fi
  dir="$(mktemp -d "${TMPDIR:-/tmp}/ensure-python.XXXXXX")"
  exe="$dir/python-$want-$a.exe"
  echo "ensure-python: downloading $url" >&2
  if ! curl -fsSL --retry 2 -o "$exe" "$url"; then echo "ensure-python: download failed: $url" >&2; rm -rf "$dir"; return 1; fi
  got="$(sha256_of "$exe")"
  if [ "$got" != "$expected" ]; then
    echo "ensure-python: SHA-256 mismatch for $url: got $got, python.org publishes $expected. Not installed." >&2
    rm -rf "$dir"; return 1
  fi
  echo "ensure-python: SHA-256 ok; installing Python $want for this user" >&2
  "$exe" /quiet InstallAllUsers=0 PrependPath=1 Include_launcher=0 Include_test=0 Shortcuts=0
  local rc=$?
  rm -rf "$dir"
  if [ "$rc" -ne 0 ]; then echo "ensure-python: the installer exited $rc" >&2; return 1; fi
  return 0
}

self_test() {
  local fails=0 total=0 dir got
  check() { total=$((total + 1)); if [ "$2" = "$3" ]; then echo "SELFTEST PASS $1"; else echo "SELFTEST FAIL $1: expected '$3', got '$2'"; fails=$((fails + 1)); fi; }
  check "the hash table is for the pinned version" "$hash_version" "$(pin)"
  check "the CI workflow reads .python-version" "$(grep -c 'python-version-file: .python-version' "$root/.github/workflows/tests.yml")" "2"
  check "no CI step pins its own python-version" "$(grep -cE "^\s*python-version: " "$root/.github/workflows/tests.yml")" "0"
  dir="$(mktemp -d "${TMPDIR:-/tmp}/ensure-python-test.XXXXXX")"
  fake() { printf '#!/bin/sh\necho %s\n' "$2" > "$dir/$1"; chmod +x "$dir/$1"; }
  fake python "3.14.7"; fake python3 "3.14.7"
  got="$(PATH="$dir:/usr/bin:/bin" LOCALAPPDATA="" bash -c ". '$0' --source-only; find_pinned 3.15.3" 2>/dev/null || echo none)"
  check "an older python on PATH is not the pin" "$got" "none"
  fake python3 "3.15.3"
  got="$(PATH="$dir:/usr/bin:/bin" LOCALAPPDATA="" bash -c ". '$0' --source-only; find_pinned 3.15.3" 2>/dev/null || echo none)"
  check "the exact pin is found by version, not by name" "$got" "python3"
  fake python3 "3.15.2"
  got="$(PATH="$dir:/usr/bin:/bin" LOCALAPPDATA="" bash -c ". '$0' --source-only; find_pinned 3.15.3" 2>/dev/null || echo none)"
  check "another patch of the same minor is not the pin" "$got" "none"
  got="$(PROCESSOR_IDENTIFIER="ARMv8 (64-bit) Family 8" bash -c ". '$0' --source-only; arch")"
  check "ARM64 Windows under x64 Git Bash picks the arm64 installer" "$got" "arm64"
  got="$(PROCESSOR_IDENTIFIER="Intel64 Family 6 Model 85" bash -c ". '$0' --source-only; arch")"
  check "x64 Windows picks the amd64 installer" "$got" "amd64"
  rm -rf "$dir"
  echo "SELFTEST $((total - fails))/$total cases"
  [ "$fails" -eq 0 ]
}

main() {
  local mode="${1:-ensure}" want found
  if [ "$mode" = "--self-test" ]; then self_test; return $?; fi
  want="$(pin)"
  if found="$(find_pinned "$want")"; then echo "$found"; return 0; fi
  case "$mode" in
    --check)
      echo "ensure-python: Python $want (.python-version) is not installed. remedy: bash tools/ensure-python.sh" >&2
      return 1 ;;
    --dry-run) install_pinned "$want" 1; return $? ;;
    ensure) ;;
    *) echo "usage: bash tools/ensure-python.sh [--check|--dry-run|--self-test]" >&2; return 2 ;;
  esac
  install_pinned "$want" 0 || return 1
  if found="$(find_pinned "$want")"; then echo "$found"; return 0; fi
  echo "ensure-python: installed, but no Python $want answers yet; open a new shell (the user PATH changed)." >&2
  return 1
}

if [ "${1:-}" != "--source-only" ]; then main "$@"; fi
