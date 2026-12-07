#!/usr/bin/env bash
# Track K: the 22 named checks, 7 main runs and 7 branch runs, alternating (main, branch, main, ...), the same three
# command lines on the same machine (cluster.sh). Usage: alternate.sh <main tree> <branch tree> [n=7]
set -uo pipefail
main=$1
branch=$2
n=${3:-7}
here=$(dirname "$0")
for i in $(seq 1 "$n"); do
  bash "$here/cluster.sh" "$main" "alt-main-$i"
  bash "$here/cluster.sh" "$branch" "alt-branch-$i"
done
echo "ALTERNATE-DONE"
