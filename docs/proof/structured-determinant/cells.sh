#!/usr/bin/env bash
# cells.sh <folder> [--reuse]: OpenFOAM's own measures of the cells under 0.15, for every mesh of measure.sh (README.md, section 4). No solve.
# 1. The Core tests build each mesh, print its determinants (<folder>/determinants.txt), and write it as a polyMesh with low-cells.txt. The writer
#    is a patch (case-writer.patch), applied for this build and taken back after the run: no Core test may write files (tools/store_subset.py).
# 2. OpenFOAM's checkMesh writes the fields nonOrthoAngle, skewness and faceWeight of each mesh (WSL; two at a time).
# 3. cells.py reads those fields at the low cells and prints the tables, with the cells' distance to the wing.
# --reuse: keep the written meshes and the fields that are there. About 45 GB of disk and 30 minutes; the folder stays out of git.
# CFDW_LEASE_DIR=<folder>: wait while JOIN-HOLD is there, hold SOLVER-BUSY while checkMesh runs, and log both in <folder>/lease.txt.
# CELLS_ONLY=<start of a check name>: only the meshes of those checks.
set -euo pipefail
out=${1:?usage: cells.sh <folder> [--reuse]}
mkdir -p "$out"; out="$(cd "$out" && pwd)"
here="$(cd "$(dirname "$0")" && pwd)"
cd "$here/../../.."
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
lease="${CFDW_LEASE_DIR:-}"; mine=""
free() { [ -z "$lease" ] || while [ -e "$lease/JOIN-HOLD" ]; do sleep 60; done; }
release() {
  [ -n "$mine" ] || return 0
  [ "$(cat "$lease/SOLVER-BUSY" 2>/dev/null)" != "$mine" ] || rm -f "$lease/SOLVER-BUSY"
  echo "$mine released $(date -u +%FT%TZ)" >> "$out/lease.txt"; mine=""
}
trap release EXIT
claim() {
  [ -n "$lease" ] || return 0
  while true; do
    free
    local line="${AGENT_SESSION:-cells.sh} checkMesh $1 $(date -u +%FT%TZ)"
    if (set -o noclobber; echo "$line" > "$lease/SOLVER-BUSY") 2>/dev/null; then
      mine="$line"
      [ -e "$lease/JOIN-HOLD" ] || return 0
      release
    fi
    sleep 60
  done
}

if [ "${2:-}" != "--reuse" ]; then
  free
  patch="$here/case-writer.patch"
  git apply "$patch"
  trap 'git apply -R "$patch"; release' EXIT
  dotnet build tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj -c Release -nologo -v q
  free
  CFDW_MESH_SURVEY=determinant CFDW_MESH_CASES="$(cygpath -w "$out")" CFD_TEST_ONLY="${CELLS_ONLY:-Structured}" \
    tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > "$out/determinants.txt"
  git apply -R "$patch"
  trap release EXIT
fi

head='FoamFile { version 2.0; format ascii; class dictionary; object'
check() {   # one mesh; checkMesh reads the three dictionaries and uses the write format only
  local case="$1" lin
  mkdir -p "$case/system"
  echo "$head controlDict; }
application simpleFoam; startFrom startTime; startTime 0; stopAt endTime; endTime 1; deltaT 1; writeControl timeStep; writeInterval 1;
writeFormat binary; writeCompression off;" > "$case/system/controlDict"
  echo "$head fvSchemes; }
ddtSchemes { default steadyState; } gradSchemes { default Gauss linear; } divSchemes { default none; }
laplacianSchemes { default Gauss linear corrected; } interpolationSchemes { default linear; } snGradSchemes { default corrected; }" > "$case/system/fvSchemes"
  echo "$head fvSolution; }
solvers { }" > "$case/system/fvSolution"
  lin="$(wsl.exe -d "$distro" -e wslpath -a "$(cygpath -m "$case")" | tr -d '\r')"
  wsl.exe -d "$distro" -e bash -c "source /usr/lib/openfoam/openfoam2512/etc/bashrc; checkMesh -case '$lin' -allGeometry -noFunctionObjects \
    -writeFields '(nonOrthoAngle skewness faceWeight)' -writeAllSurfaceFields" > "$case/log.checkMesh" 2>&1
}
todo=()
for low in "$out"/*/low-cells.txt; do
  case="$(dirname "$low")"
  [ -s "$case/constant/face_faceWeight" ] && grep -q '^End' "$case/log.checkMesh" || todo+=("$case")
done
for ((i = 0; i < ${#todo[@]}; i += 2)); do
  claim "$(basename "${todo[i]}")${todo[i+1]:+ $(basename "${todo[i+1]}")}"
  pids=()
  for case in "${todo[@]:i:2}"; do check "$case" & pids+=($!); done
  for pid in "${pids[@]}"; do wait "$pid"; done
  release
done
py -3.15 "$here/cells.py" "$(cygpath -m "$out")"
