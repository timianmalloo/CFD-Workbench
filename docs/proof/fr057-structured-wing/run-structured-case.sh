#!/usr/bin/env bash
# FR-057 (Ruling 327 D2): the 3D wing case of the example design through the product pipeline, meshed by the structured
# route (cfd-run run --mesher structured): build, checkMesh, the R1-R5 gate, decomposePar, 16-rank simpleFoam,
# reconstructPar, harvest. Same capture as the 2D case's script; usage: run-structured-case.sh <output-dir>.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
CFDW_MESHER=structured exec bash "$here/../w6a-valid-case/run-valid-case.sh" "$@"
