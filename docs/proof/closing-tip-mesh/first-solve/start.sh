#!/usr/bin/env bash
# The one start of the prepared first solve. It refuses beside a join or another solve, on another mesh than the checked one, and on a used folder.
# Usage (Git bash, repo root): bash docs/proof/closing-tip-mesh/first-solve/start.sh <case folder> [--check]
#   --check: every refusal is tried and nothing is started.
# Steps as the product's own (ICfdRunSubstrate.ParallelSolveAsync): decomposePar, simpleFoam on 16 ranks, reconstructPar -latestTime.
# The machine's locks: CFDW_LEASE_DIR (the primary checkout's .tmp-cfd). SOLVER-BUSY is held from the first step to the last.
set -uo pipefail
case_dir="${1:?case folder}"; only_check="${2:-}"
locks="${CFDW_LEASE_DIR:-/d/Projects/CFD-Workbench/.tmp-cfd}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
refuse() { echo "REFUSED: $1. Nothing was started."; exit 3; }
# -e runs the command itself; with -- a shell in between would read the bars of a search pattern as pipes.
in_distro() { MSYS_NO_PATHCONV=1 wsl.exe -d "$distro" -u root -e "$@"; }

[ -f "$case_dir/mesh-record.json" ] || refuse "there is no mesh-record.json; run prepare.cs first"
[ -d "$locks" ] || refuse "the folder of the machine's locks is not there"
for hold in JOIN-HOLD JOIN-PENDING; do [ -e "$locks/$hold" ] && refuse "a join holds the machine ($hold)"; done
[ -e "$locks/SOLVER-BUSY" ] && refuse "another solver step runs: $(cat "$locks/SOLVER-BUSY")"
running="$(in_distro pgrep -l 'simpleFoam|mpirun|decomposePar|checkMesh|SU2_CFD' | tr -d '\r')"; seen=$?
[ "$seen" -gt 1 ] && refuse "the solver's Linux system did not answer"
[ -n "$running" ] && refuse "a solver process runs in the Linux system: $(echo "$running" | head -1)"
cores="$(in_distro nproc | tr -d '\r')"; [ "${cores:-0}" -ge 16 ] || refuse "the solve needs 16 cores and the Linux system has ${cores:-none}"
compgen -G "$case_dir/processor*" > /dev/null && refuse "the case was started before; prepare a new folder"
for name in points faces owner neighbour boundary; do
  want="$(sed -n "s/^ *\"$name\": \"\([0-9a-f]*\)\".*/\1/p" "$case_dir/mesh-record.json")"
  have="$(sha256sum "$case_dir/constant/polyMesh/$name" 2>/dev/null | cut -d' ' -f1)"
  [ -n "$want" ] && [ "$want" = "$have" ] || refuse "the mesh is not the checked one ($name differs)"
done
want="$(sed -n 's/^ *"stlSha256": "\([0-9a-f]*\)".*/\1/p' "$case_dir/mesh-record.json")"
[ "$want" = "$(sha256sum "$case_dir/constant/triSurface/wing.stl" | cut -d' ' -f1)" ] || refuse "the reference STL is not the drawn wing's"
win="$(cd "$case_dir" && pwd -W)"; lin="$(in_distro wslpath -a "$win" | tr -d '\r')"
# The steps run through this file, in the case folder and with OpenFOAM's own settings.
printf '%s\n' 'source /usr/lib/openfoam/openfoam2512/etc/bashrc' 'cd "$1" || exit 1; shift' 'exec "$@"' > "$case_dir/step.sh"
found="$(in_distro bash "$lin/step.sh" "$lin" which decomposePar mpirun simpleFoam reconstructPar 2>/dev/null | wc -l)"
[ "$found" -eq 4 ] || refuse "OpenFOAM's programs are not all found in the Linux system ($found of 4)"
if [ "$only_check" = "--check" ]; then echo "READY: no refusal; nothing was started"; exit 0; fi

mine="${AGENT_SESSION:-first-solve} simpleFoam $(date -u +%FT%TZ)"
(set -o noclobber; echo "$mine" > "$locks/SOLVER-BUSY") 2>/dev/null || refuse "another solver step took the lock just now"
trap '[ "$(cat "$locks/SOLVER-BUSY" 2>/dev/null)" = "$mine" ] && rm -f "$locks/SOLVER-BUSY"' EXIT
# A join that began between the first look and the lock goes first.
for hold in JOIN-HOLD JOIN-PENDING; do [ -e "$locks/$hold" ] && refuse "a join holds the machine ($hold)"; done
step() {
  local name="$1"; shift
  date -u +"%FT%TZ $name starts"
  in_distro bash "$lin/step.sh" "$lin" "$@" > "$case_dir/log.$name" 2>&1; local code=$?
  date -u +"%FT%TZ $name exit $code"
  return $code
}
step decomposePar decomposePar -force || exit 1
step simpleFoam mpirun --allow-run-as-root -np 16 simpleFoam -parallel || exit 1
step reconstructPar reconstructPar -latestTime || exit 1
echo "ENDED. Judge it: py -3.15 docs/proof/closing-tip-mesh/first-solve/judge.py \"$case_dir\""
