#!/usr/bin/env bash
# checkmesh.sh <out folder> <wing.foil>: OpenFOAM's own checkMesh on the mesh that a run would make of the wing, with the run's options. No solve.
# About 3 GB of disk a wing; the folder stays out of git. CFDW_LEASE_DIR=<folder>: hold SOLVER-BUSY there while it runs.
set -euo pipefail
out=${1:?out folder}; foil=${2:?wing.foil}; name="$(basename "$foil" .foil)"
mkdir -p "$out/$name"; case="$(cd "$out/$name" && pwd)"; foil="$(cygpath -m "$(realpath "$foil")")"
cd "$(dirname "$0")/../../.."
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"; lease="${CFDW_LEASE_DIR:-}"
if [ -n "$lease" ]; then
  until (set -o noclobber; echo "${AGENT_SESSION:-checkmesh.sh} $name $(date -u +%FT%TZ)" > "$lease/SOLVER-BUSY") 2>/dev/null; do sleep 20; done
  trap 'rm -f "$lease/SOLVER-BUSY"' EXIT
fi
dotnet run -c Release docs/proof/mesh-fixture-wings/write-case.cs -- "$foil" "$(cygpath -m "$case")"
lin="$(wsl.exe -d "$distro" -e wslpath -a "$(cygpath -m "$case")" | tr -d '\r')"
wsl.exe -d "$distro" -e bash -c "source /usr/lib/openfoam/openfoam2512/etc/bashrc; checkMesh -case '$lin' -allGeometry -allTopology" > "$case/log.checkMesh" 2>&1
grep -E 'non-orthogonality Max|Max skewness|Max aspect|interpolation weight : min|cells:|\*\*\*|Failed|Mesh OK' "$case/log.checkMesh"
