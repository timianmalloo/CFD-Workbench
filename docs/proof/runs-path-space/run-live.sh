#!/usr/bin/env bash
# Live proof for the runs-path defect (T5 run 233f46f9: checkMesh exited at start-up on a runs root holding a space).
# Two runs through the product pipeline (CfdCasePipelineService + LocalCfdRunSubstrate, the substrate and HOME controlDict every
# product surface uses), each under a runs folder with a space in two segments, as a profile named "Jane Doe" and
# "%LOCALAPPDATA%\CFD Workbench" would give:
#   1. the root 2D-section case, 100 SIMPLE iterations: blockMesh, checkMesh, serial simpleFoam;
#   2. the 3D wing on the structured mesh, 20 iterations: the product's mesh, checkMesh, decomposePar, mpirun -np 16 simpleFoam
#      -parallel, reconstructPar. 20 iterations only prove the parallel start; the run is not meant to converge, so the flow
#      sample (converged runs only) does not run.
# Needs: Windows, the WSL2 distro cfdw-openfoam2512-arm64 with 16 cores, the solver lease (never beside another solve).
# Output stays under .tmp-cfd/ (git-ignored; the logs carry the host and user names).
# Usage: bash docs/proof/runs-path-space/run-live.sh
set -euo pipefail
cd "$(dirname "$0")/../../.."
base=".tmp-cfd/runs path proof $(date -u +%Y%m%dT%H%M%SZ)"
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release -v q -nologo
status=0

# Checks one app's log: it started under the spaced path (no stripInvalid) and printed the M1 banner.
check_app() {
  local case_dir=$1 app=$2 log="$1/log.$2"
  if [ ! -f "$log" ]; then echo "FAIL $app: no log"; status=1; return; fi
  if grep -q "stripInvalid" "$log"; then echo "FAIL $app: fileName::stripInvalid"; status=1; return; fi
  if ! grep -q "Disallowing user-supplied system call operations" "$log"; then echo "FAIL $app: no M1 Disallowing banner"; status=1; return; fi
  echo "PASS $app: started under a path with spaces, M1 banner present"
}

# Runs one case under its own spaced runs folder; prints the case folder on the last line.
run_case() {
  local name=$1; shift
  local runs="$base/$name/Jane Doe/AppData/Local/CFD Workbench/cfd-runs"
  mkdir -p "$runs"
  local started=$SECONDS
  set +e
  "$cli" cfd-run run example "$@" --out "$base/$name/run.cfdw.json" --runs "$(cd "$runs" && (pwd -W 2>/dev/null || pwd))" \
    > "$base/$name/cli.log" 2>&1
  local cli_exit=$?
  set -e
  echo "== $name: cli exit $cli_exit after $((SECONDS - started)) s (log: $base/$name/cli.log)" >&2
  find "$runs" -mindepth 2 -maxdepth 2 -type d -path "*/runs/*" | head -n 1
}

case2d=$(run_case section --section root --max-iterations 100)
if [ -z "$case2d" ]; then echo "FAIL 2D: no case folder staged"; status=1; else
  for app in blockMesh checkMesh simpleFoam; do check_app "$case2d" "$app"; done
  if grep -q "Mesh OK\|Failed [0-9]* mesh checks" "$case2d/log.checkMesh" 2>/dev/null; then echo "PASS 2D checkMesh: ran its checks"; else echo "FAIL 2D checkMesh: no check summary"; status=1; fi
  if grep -q "^Time = " "$case2d/log.simpleFoam" 2>/dev/null; then echo "PASS 2D simpleFoam: iterated (last $(grep "^Time = " "$case2d/log.simpleFoam" | tail -n 1))"; else echo "FAIL 2D simpleFoam: no iteration"; status=1; fi
fi

case3d=$(run_case wing --mesher structured --max-iterations 20)
if [ -z "$case3d" ]; then echo "FAIL 3D: no case folder staged"; status=1; else
  if [ -f "$case3d/log.structuredMesh" ]; then echo "PASS 3D mesh: $(head -n 1 "$case3d/log.structuredMesh")"; else echo "FAIL 3D mesh: no structured mesh log"; status=1; fi
  for app in checkMesh decomposePar mpirun reconstructPar; do check_app "$case3d" "$app"; done
  if grep -q "Mesh OK\|Failed [0-9]* mesh checks" "$case3d/log.checkMesh" 2>/dev/null; then echo "PASS 3D checkMesh: ran its checks"; else echo "FAIL 3D checkMesh: no check summary"; status=1; fi
  if grep -q "^nProcs *: *16" "$case3d/log.mpirun" 2>/dev/null; then echo "PASS 3D mpirun: 16 ranks"; else echo "FAIL 3D mpirun: not 16 ranks"; status=1; fi
  if grep -q "^Time = " "$case3d/log.mpirun" 2>/dev/null; then echo "PASS 3D simpleFoam -parallel: iterated (last $(grep "^Time = " "$case3d/log.mpirun" | tail -n 1))"; else echo "FAIL 3D simpleFoam -parallel: no iteration"; status=1; fi
fi
exit $status
