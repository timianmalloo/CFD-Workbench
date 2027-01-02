#!/usr/bin/env bash
# Run inside cfdw-openfoam2512-arm64. No setup, build or solver discovery.
set -euo pipefail
here=$(cd -- "$(dirname -- "$0")" && pwd)
export OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MKL_NUM_THREADS=1 LC_ALL=C
export OMPI_ALLOW_RUN_AS_ROOT=1 OMPI_ALLOW_RUN_AS_ROOT_CONFIRM=1
exec python3 -B "$here/run.py" "$@"
