#!/usr/bin/env bash
# runs-root-guard.sh - a test run leaves nothing in the real CFD run folder root (item 4, FR-080).
#
#   bash tools/runs-root-guard.sh snapshot <file>   write the folder names under the real runs root, sorted
#   bash tools/runs-root-guard.sh compare <file>    list them again; exit 1 and name every folder that appeared or vanished
#
# The real root is %LOCALAPPDATA%\CFD Workbench\cfd-runs (LocalCfdRunSubstrateFactory.DefaultRunsRoot). Tests inject a
# temporary root, so the suite must not change it. This script only lists: it never deletes, whatever it finds.
# CFDW_RUNS_ROOT_GUARD_ROOT replaces the root (tests/test_runs_root_guard.py). Where LOCALAPPDATA is unset (Linux CI) there is
# no real root: both commands print that and exit 0.
set -uo pipefail

root="${CFDW_RUNS_ROOT_GUARD_ROOT:-}"
if [ -z "$root" ] && [ -n "${LOCALAPPDATA:-}" ]; then root="$LOCALAPPDATA/CFD Workbench/cfd-runs"; fi

list() {
  [ -d "$root" ] || return 0
  find "$root" -mindepth 1 -maxdepth 1 -printf '%f\n' | LC_ALL=C sort
}

case "${1:-}" in
  snapshot)
    [ -n "${2:-}" ] || { echo "usage: runs-root-guard.sh snapshot <file>"; exit 64; }
    if [ -z "$root" ]; then echo "runs-root guard: no LOCALAPPDATA, no real runs root to list"; : > "$2"; exit 0; fi
    list > "$2"
    echo "runs-root guard: $(wc -l < "$2" | tr -d ' ') folder(s) under $root before the suite"
    ;;
  compare)
    [ -n "${2:-}" ] && [ -f "$2" ] || { echo "usage: runs-root-guard.sh compare <snapshot file>"; exit 64; }
    [ -n "$root" ] || exit 0
    after="$(mktemp)"
    list > "$after"
    appeared="$(LC_ALL=C comm -13 "$2" "$after")"
    vanished="$(LC_ALL=C comm -23 "$2" "$after")"
    rm -f "$after"
    if [ -z "$appeared" ] && [ -z "$vanished" ]; then echo "runs-root guard: the real runs root is unchanged"; exit 0; fi
    echo "RUNS-ROOT-CHANGED a test touched the real runs root $root"
    if [ -n "$appeared" ]; then
      echo "  left behind (never deleted by this script; remove by hand once the cause is fixed):"
      printf '%s\n' "$appeared" | sed 's/^/    /'
    fi
    if [ -n "$vanished" ]; then echo "  vanished:"; printf '%s\n' "$vanished" | sed 's/^/    /'; fi
    exit 1
    ;;
  *) echo "usage: runs-root-guard.sh snapshot|compare <file>"; exit 64 ;;
esac
