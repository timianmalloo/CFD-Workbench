#!/usr/bin/env bash
# Inside WSL, with an already written StructuredWingMesh polyMesh.
set -euo pipefail
here=$(cd -- "$(dirname -- "$0")" && pwd)
if (( $# < 1 || $# > 2 )); then
    echo "usage: bash run.sh POLYMESH [NEW.su2]" >&2
    exit 2
fi
# KiB of virtual address space. 3,891,200,000 bytes including the interpreter.
ulimit -v 3800000
python3 -B "$here/selftest.py"
exec python3 -B -u "$here/wing.py" "$@"
