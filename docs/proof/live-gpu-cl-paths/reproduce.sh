#!/usr/bin/env bash
set -euo pipefail

# Measures the Live GPU tier's Cl on each path, one process for each, and prints the table into the folder of the first argument.
# The path "hardware" needs a Direct3D 11 GPU; measure.cs stops when the path that ran is not the path that was asked for.

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="${1:?usage: reproduce.sh <folder for the output>}"
mkdir -p "$out"
native() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else printf '%s\n' "$1"; fi; }
program="$(native "$here")/measure.cs"
folder="$(native "$(cd "$out" && pwd)")"

for path in hardware warp managed preview direct12 direct64; do
  dotnet run -c Release "$program" -- path "$path" "$folder/$path.tsv"
  head -1 "$out/$path.tsv"
done
dotnet run -c Release "$program" -- table "$folder" > "$out/table.md"
