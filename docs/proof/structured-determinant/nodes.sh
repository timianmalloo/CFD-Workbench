#!/usr/bin/env bash
# nodes.sh <folder>: is the fine level of FR-086 made today the one that FR-086 ran (README.md, section 4)? It checks 7b8f4d62 out in a throwaway
# worktree, writes the case and its mesh with both builds, and compares every case file, node, face, owner and neighbour. No solve, no WSL;
# about 5 GB and 2 minutes. CFDW_LEASE_DIR=<folder>: wait while JOIN-HOLD is there. NODES_OLD=<folder>: where the checkout goes.
set -euo pipefail
out=${1:?usage: nodes.sh <folder>}
mkdir -p "$out"; out="$(cd "$out" && pwd)"
here="$(cd "$(dirname "$0")" && pwd)"
root="$(git -C "$here" rev-parse --show-toplevel)"
old="${NODES_OLD:-$out/checkout-7b8f4d62}"
free() { [ -z "${CFDW_LEASE_DIR:-}" ] || while [ -e "$CFDW_LEASE_DIR/JOIN-HOLD" ]; do sleep 60; done; }
trap 'git -C "$root" worktree remove --force "$old"' EXIT
git -C "$root" worktree add --quiet --detach "$old" 7b8f4d62
at=docs/proof/structured-determinant
mkdir -p "$old/$at"; cp "$here/write-mesh.cs" "$old/$at/"
for tree in "$old" "$root"; do
  name=today; [ "$tree" = "$root" ] || name=7b8f4d62
  free
  (cd "$tree" && dotnet run -c Release "$at/write-mesh.cs" -- src/CfdWorkbench.Desktop/Assets/example.foil "$(cygpath -m "$out")/$name") > "$out/$name.txt" \
    || { cat "$out/$name.txt"; exit 1; }
  echo "$name ($(git -C "$tree" rev-parse --short=8 HEAD)): $(cat "$out/$name.txt")"
done
if diff -r "$out/7b8f4d62/case" "$out/today/case"; then echo "the same case text"; else echo "NOT the same case text"; fi
py -3.15 "$here/nodes.py" "$(cygpath -m "$out")/7b8f4d62/polyMesh" "$(cygpath -m "$out")/today/polyMesh"
