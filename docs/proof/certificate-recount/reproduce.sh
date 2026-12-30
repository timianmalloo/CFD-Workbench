#!/usr/bin/env bash
set -euo pipefail

# Runs measure.cs on the build before the recount (223d8797, in a throwaway worktree) and on this one, then lets the build before
# read the files that only this build can write. Everything that is printed goes to the folder named by the first argument.

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(git -C "$here" rev-parse --show-toplevel)"
before=223d8797
out="${1:?usage: reproduce.sh <folder for the output>}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
scratch="$(mktemp -d)"
old="$scratch/before"

cleanup() {
  git -C "$root" worktree remove --force "$old" >/dev/null 2>&1 || true
  rm -rf "$scratch"
}
trap cleanup EXIT

native() { if command -v cygpath >/dev/null 2>&1; then cygpath -w "$1"; else printf '%s\n' "$1"; fi; }
sums() { (cd "$files" && sha256sum *seven.*); }
# The command line of one build on each file: its exit code, then its code line.
inspect() {
  local cli="$1" file code
  for file in "$files"/*seven.*; do
    code=0
    dotnet "$cli" inspect "$(native "$file")" --json > "$scratch/inspect.json" 2>&1 || code=$?
    echo "$(basename "$file"): inspect exit $code $(grep -m1 -oE '"code": *"[A-Z-]+"' "$scratch/inspect.json" || true)"
  done
}

git -C "$root" worktree add --detach "$old" "$before" >/dev/null
mkdir -p "$old/docs/proof/certificate-recount"
cp "$here/measure.cs" "$old/docs/proof/certificate-recount/"
for tree in "$old" "$root"; do dotnet build "$tree/src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj" -c Release -v quiet --nologo; done
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.dll

files="$scratch/files"
mkdir "$files"
dotnet run -c Release "$here/measure.cs" -- make "$(native "$files")" > "$out/files.txt"
sums > "$scratch/sums-made"
{ echo "== this build"; dotnet run -c Release "$here/measure.cs" -- read "$(native "$files")"; inspect "$root/$cli"
  echo "== $before"; dotnet run -c Release "$old/docs/proof/certificate-recount/measure.cs" -- read "$(native "$files")"; inspect "$old/$cli"; } >> "$out/files.txt"
sums > "$scratch/sums-read"
cmp "$scratch/sums-made" "$scratch/sums-read"
echo "every file has the SHA-256 that it was made with" >> "$out/files.txt"

# Before, after, before, after: a drift of the machine shows as a difference between two runs of one build.
for turn in 1 2; do
  dotnet run -c Release "$old/docs/proof/certificate-recount/measure.cs" -- table > "$out/table-before-$turn.md"
  dotnet run -c Release "$here/measure.cs" -- table > "$out/table-after-$turn.md"
done
for points in 10 32; do dotnet run -c Release "$here/measure.cs" -- next "$points" > "$out/next-$points.md"; done
