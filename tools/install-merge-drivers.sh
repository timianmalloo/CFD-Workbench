#!/usr/bin/env bash
# Register the repo-local git merge drivers that .gitattributes names and the pack's `coord-core.py install` does not
# (driver config lives in .git/config, which is not committed). Run once per clone, from the checkout whose tools/ you want
# git to call (worktrees share the clone's config, so the primary checkout is the usual place); tools/setup-clone.sh runs it:
#   tools/install-merge-drivers.sh
#   tools/install-merge-drivers.sh --self-test   a fake python3 on PATH, as the Windows Store alias is one (under 5 s)
# defect-register: tools/merge-defect-register.py for docs/lessons/defect-classes.md (JOIN-LOG-CONFLICT). A clone without
# this registration falls back to git's normal text merge, so nothing breaks; the register just conflicts as before.
# A registration with a Python that does not run is worse: every merge of the register fails. So the interpreter comes from
# tools/py-resolve.sh, never from a name on PATH, and what git will call is read back and must print a version.
# Bash 3.2-safe.
set -eu
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && { pwd -W 2>/dev/null || pwd -P; })"

# repository: the Python in its registered driver runs, or exit 1.
check_driver() {
  local line python version
  line="$(git -C "$1" config --get merge.defect-register.driver)" || line=""
  python="${line#\"}"; python="${python%%\"*}"
  version="$([ -n "$python" ] && "$python" -c 'import sys; print("Python %d.%d" % sys.version_info[:2])' 2>/dev/null)" || version=""
  case "$version" in
    "Python "*) echo "merge driver defect-register: $version";;
    *) echo "MERGE-DRIVER-DEAD the Python of merge.defect-register.driver prints no version (remedy: bash tools/install-merge-drivers.sh)" >&2; return 1;;
  esac
}

install_driver() {  # repository
  local python
  . "$root/tools/py-resolve.sh"
  python="$(py -c 'import sys; print(sys.executable.replace(chr(92), "/"))' | tr -d '\r')" && [ -n "$python" ] || return 1
  git -C "$1" config merge.defect-register.name "defect-classes register: resolve whole-entry adds and strict extensions"
  git -C "$1" config merge.defect-register.driver "\"$python\" \"$root/tools/merge-defect-register.py\" %O %A %B %P"
  check_driver "$1"
}

self_test() {
  local dir fails=0
  dir=$(mktemp -d "${TMPDIR:-/tmp}/merge-drivers.XXXXXX")
  mkdir "$dir/bin"; git init -q "$dir/repo"
  # The Store alias: a python3 (and a python) that prints a hint, runs nothing and exits 49.
  for name in python3 python; do printf '#!/bin/sh\necho "Python was not found; run without arguments to install from the Microsoft Store" >&2\nexit 49\n' > "$dir/bin/$name"; chmod +x "$dir/bin/$name"; done
  row() {  # label, expected exit, command...
    local label="$1" want="$2" rc=0; shift 2
    "$@" > "$dir/out" 2>&1 || rc=$?
    if [ "$rc" -eq "$want" ]; then echo "SELFTEST PASS $label"; else echo "SELFTEST FAIL $label: exit $rc, expected $want"; fails=$((fails + 1)); fi
  }
  row "no driver at all is red" 1 check_driver "$dir/repo"
  git -C "$dir/repo" config merge.defect-register.driver "\"$dir/bin/python3\" \"x.py\" %O %A %B %P"
  row "a driver with the Store alias is red" 1 check_driver "$dir/repo"
  row "an install with the Store alias first on PATH takes the pinned Python" 0 env PATH="$dir/bin:$PATH" bash "${BASH_SOURCE[0]}" --into "$dir/repo"
  row "the driver that it wrote runs" 0 check_driver "$dir/repo"
  rm -rf "$dir"
  echo "SELFTEST install-merge-drivers: 4 rows, $fails red"
  [ "$fails" -eq 0 ]
}

case "${1:-}" in
  --self-test) self_test;;
  --into) install_driver "$2";;
  "") install_driver "$root";;
  *) echo "usage: install-merge-drivers.sh [--self-test]" >&2; exit 2;;
esac
