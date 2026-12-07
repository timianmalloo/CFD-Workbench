#!/usr/bin/env bash
# Track K: n runs, alternating over one or more trees, with the same command line on the same machine.
# Usage: rings.sh <n> <prefix> <only|-> <tree>[=<name>] [<tree>[=<name>] ...]
#   rings.sh 3 base - /d/Projects/CFD-Workbench-main-k=main                      3 full readiness rings on main
#   rings.sh 7 alt "Properties_MultiplePoints_,GroupDrag_" <main>=main <branch>=branch   7+7 alternating
# Each run is one ring.sh call; the label is <prefix>-<name>-<i>.
set -uo pipefail
n=$1
prefix=$2
only=$3
shift 3
[ "$only" = "-" ] && only=""
here=$(dirname "$0")
for i in $(seq 1 "$n"); do
  for spec in "$@"; do
    tree=${spec%%=*}
    name=${spec#*=}
    bash "$here/ring.sh" "$tree" "$prefix-$name-$i" "$only"
  done
done
echo "RINGS-DONE $prefix"
