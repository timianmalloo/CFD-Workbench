#!/usr/bin/env bash
# checkMesh of OpenFOAM v2512 (WSL) on the meshes this spike writes. No solve.
# Usage (Git bash, repo root): bash docs/proof/closing-tip-mesh/checkmesh.sh <out folder> <wing.foil> [mesher arguments...]
#   With --today among the arguments it checks the mesh of the present mesher on that wing.
# The mesh is copied into the distro's own file system for the check (reading it over the shared drive is slow) and removed after it.
# SOLVER-BUSY is held while checkMesh runs, when CFDW_LEASE_DIR names the folder of the machine's locks. Five minutes at most.
set -uo pipefail
out="${1:?out folder}"; foil="${2:?foil}"; shift 2
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
mkdir -p "$out/system"
exe=docs/proof/closing-tip-mesh/mesher/bin/Release/net10.0/ClosingTipMesh.exe
"$exe" "$foil" "$@" --volume --write "$out" > "$out/mesher.txt" 2>&1
echo "mesher exit $?"
head='FoamFile { version 2.0; format ascii; class dictionary; object'
printf '%s controlDict; }\napplication simpleFoam; startFrom startTime; startTime 0; stopAt endTime; endTime 1; deltaT 1; writeControl timeStep; writeInterval 1;\n' "$head" > "$out/system/controlDict"
printf '%s fvSchemes; }\nddtSchemes { default steadyState; } gradSchemes { default Gauss linear; } divSchemes { default none; }\nlaplacianSchemes { default Gauss linear corrected; } interpolationSchemes { default linear; } snGradSchemes { default corrected; }\n' "$head" > "$out/system/fvSchemes"
printf '%s fvSolution; }\nsolvers { }\n' "$head" > "$out/system/fvSolution"
lock=""; mine="${AGENT_SESSION:-closing-tip} checkMesh $(date -u +%FT%TZ)"
if [ -n "${CFDW_LEASE_DIR:-}" ]; then
  until (set -o noclobber; echo "$mine" > "$CFDW_LEASE_DIR/SOLVER-BUSY") 2>/dev/null; do sleep 20; done
  lock="$CFDW_LEASE_DIR/SOLVER-BUSY"
fi
trap '[ -n "$lock" ] && [ "$(cat "$lock" 2>/dev/null)" = "$mine" ] && rm -f "$lock"' EXIT
win="$(cd "$out" && pwd -W)"
lin="$(MSYS_NO_PATHCONV=1 wsl.exe -d "$distro" -- wslpath -a "$win" | tr -d '\r')"
# The commands go in as a file: wsl.exe expands a variable in them before bash sees it.
printf '%s\n' 'source /usr/lib/openfoam/openfoam2512/etc/bashrc' 't="$(mktemp -d)"; trap "rm -rf \"$t\"" EXIT' \
  'cp -r "$1/constant" "$1/system" "$t/" && checkMesh -case "$t" -allGeometry -allTopology -noFunctionObjects' > "$out/run.sh"
MSYS_NO_PATHCONV=1 timeout 300 wsl.exe -d "$distro" -- bash "$lin/run.sh" "$lin" > "$out/checkMesh.log" 2>&1
echo "checkMesh exit $?"
grep -E '^ +(cells|hexahedra|points|internal faces):|aspect ratio|non-orthogonality|skewness|Failed|Mesh OK|\*\*\*|pyramids|weight|FATAL|determinant' "$out/checkMesh.log"
grep -E '^(PASS|FAIL) MESH' "$out/mesher.txt"
