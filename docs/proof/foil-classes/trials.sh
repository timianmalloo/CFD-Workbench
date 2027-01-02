#!/usr/bin/env bash
# trials.sh <mesh|check|judge>: the three trial meshes of docs/design/foil-classes.md, section 13. No solve.
#   mesh    the closing-tip mesher on each wing that has no mesh yet, at 3 degrees and a first cell of 1.40 um. No WSL.
#   check   OpenFOAM's checkMesh on those same files, all three. In WSL: refused while SOLVER-BUSY stands, unless SOLVE_PAUSED=1 says that the solve is paused.
#   judge   reads the files and writes trials/verdicts.tsv; then run.sh classifies by it.
# A time limit (exit 124: 600 s for a mesh, 300 s for a check) leaves a trial not judged. Remove its .exit file to run it the one more time that the rule allows.
# CLOSING_TIP names the worktree of 8w/ms-r4-closing-tip with its program built; RUNS the folder of the meshes.
set -u
here=$(cd "$(dirname "$0")" && pwd); root=$(cd "$here/../../.." && pwd)
command -v cygpath > /dev/null && { here=$(cygpath -m "$here"); root=$(cygpath -m "$root"); }
spike="${CLOSING_TIP:-$root/../CFD-Workbench-8w-ms-r4-closing-tip}/docs/proof/closing-tip-mesh/mesher"
runs="${RUNS:-$root/.tmp-cfd/m1}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
wings=(recipe-SweptInflectedSurf-tip-chord-10-and-round-tip hard-FOIL1-round-tip recipe-Bell-tip-chord-14-and-round-tip)

mesh_one() {
  local out="$runs/$1"
  [ -e "$out/mesher.exit" ] && { echo "$1 has its mesh"; return; }
  rm -rf "$out"; mkdir -p "$out"
  timeout 600 "$spike/bin/Release/net10.0/ClosingTipMesh.exe" "$here/trials/$1.foil" --cell 1.40 --angle 3 --volume --write "$out" > "$out/mesher.txt" 2>&1
  echo $? > "$out/mesher.exit"; echo "$1 mesher exit $(cat "$out/mesher.exit")"
}

check_one() {
  local out="$runs/$1" head='FoamFile { version 2.0; format ascii; class dictionary; object' lin
  [ "$(cat "$out/mesher.exit" 2> /dev/null)" = 0 ] || { echo "$1 has no mesh to check"; return; }
  [ -e "$out/checkMesh.exit" ] && { echo "$1 has its check"; return; }
  mkdir -p "$out/system"
  printf '%s controlDict; }\napplication simpleFoam; startFrom startTime; startTime 0; stopAt endTime; endTime 1; deltaT 1; writeControl timeStep; writeInterval 1;\n' "$head" > "$out/system/controlDict"
  printf '%s fvSchemes; }\nddtSchemes { default steadyState; } gradSchemes { default Gauss linear; } divSchemes { default none; }\nlaplacianSchemes { default Gauss linear corrected; } interpolationSchemes { default linear; } snGradSchemes { default corrected; }\n' "$head" > "$out/system/fvSchemes"
  printf '%s fvSolution; }\nsolvers { }\n' "$head" > "$out/system/fvSolution"
  lin="$(MSYS_NO_PATHCONV=1 wsl.exe -d "$distro" -- wslpath -a "$out" | tr -d '\r')"
  # The commands go in as a file: wsl.exe expands a variable in them before bash sees it. The exit status is checkMesh's own, or 124.
  printf '%s\n' 'source /usr/lib/openfoam/openfoam2512/etc/bashrc' 't="$(mktemp -d)"; trap "rm -rf \"$t\"" EXIT' \
    'cp -r "$1/constant" "$1/system" "$t/" || exit 70' 'timeout 300 checkMesh -case "$t" -allGeometry -allTopology -noFunctionObjects' > "$out/check.sh"
  MSYS_NO_PATHCONV=1 wsl.exe -d "$distro" -- bash "$lin/check.sh" "$lin" > "$out/checkMesh.log" 2>&1
  echo $? > "$out/checkMesh.exit"; echo "$1 checkMesh exit $(cat "$out/checkMesh.exit")"
}

case "${1:-}" in
  mesh) for wing in "${wings[@]}"; do mesh_one "$wing"; done ;;
  check)
    busy="${CFDW_LEASE_DIR:-$root/../CFD-Workbench/.tmp-cfd}/SOLVER-BUSY"
    if [ -e "$busy" ] && [ "${SOLVE_PAUSED:-0}" != 1 ]; then echo "a solve holds WSL: $(cat "$busy")"; exit 3; fi
    for wing in "${wings[@]}"; do check_one "$wing"; done ;;
  judge)
    dotnet build "$here/judge" -c Release -nologo -v q -nodeReuse:false "-p:ClosingTip=$spike" || exit 1
    "$here/judge/bin/Release/net10.0/TrialJudge.exe" "${VERDICTS:-$here/trials/verdicts.tsv}" "$here/trials" "$runs" "$spike/bin/Release/net10.0/ClosingTipMesh.dll" "${wings[@]}" ;;
  *) sed -n 2,7p "$0"; exit 2 ;;
esac
