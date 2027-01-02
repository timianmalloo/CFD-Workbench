#!/usr/bin/env bash
# The confirmation by SU2 itself: one iteration for each job. Run inside cfdw-openfoam2512-arm64.
# usage: run.sh <folder with the .su2 files> <new folder> [<mesh>:<ranks> ...]   at most 8 ranks
# Without jobs: box, boxturned and section on 1 rank, slab on 1, 2, 6 and 8.
# It starts SU2_CFD only, touches no other process, and refuses while another solve holds SOLVER-BUSY.
set -euo pipefail
here=$(cd -- "$(dirname -- "$0")" && pwd)
meshes=$(realpath -- "$1")
solver=/var/tmp/cfdw-xs-r1/su2-install/bin/SU2_CFD
lock=/mnt/d/Projects/CFD-Workbench/.tmp-cfd/SOLVER-BUSY
export OMP_NUM_THREADS=1 OMPI_ALLOW_RUN_AS_ROOT=1 OMPI_ALLOW_RUN_AS_ROOT_CONFIRM=1
( set -o noclobber; echo "su2-mesh-signs $$" > "$lock" )
trap 'rm -f -- "$lock"' EXIT
mkdir -- "$2"; out=$(realpath -- "$2")
shift 2
if (( $# == 0 )); then set -- box:1 boxturned:1 section:1 slab:1 slab:2 slab:6 slab:8; fi
for job; do
  mesh=${job%:*} n=${job#*:}
  mkdir -p "$out/$mesh/ranks-$n"; cd "$out/$mesh/ranks-$n"
  config=$here/../su2-wing-run/wing.cfg.in
  if [ "$mesh" = section ]; then config=$here/../su2-section-mesh/section.cfg; fi
  # The forces of one iteration mean nothing, so the reference area and chord are 1.
  sed -e 's/@AREA@/1/; s/@CHORD@/1/; s/@COUNT@/1/; s/@AFTER@/2/; s/^ITER=.*/ITER= 1/' \
      -e "s|^MESH_FILENAME=.*|MESH_FILENAME= $meshes/$mesh.su2|" -e '/^OUTPUT_FILES=/d; /^OUTPUT_WRT_FREQ=/d' "$config" > mesh.cfg
  printf '%s\n' 'OUTPUT_FILES= ( RESTART_ASCII )' 'RESTART_FILENAME= points' \
      'VOLUME_OUTPUT= ( COORDINATES, SOLUTION, MESH_QUALITY, MPI )' >> mesh.cfg
  one=(); if (( n == 1 )); then one=(--mca osc pt2pt); fi
  mpirun -n "$n" "${one[@]}" "$solver" mesh.cfg > solver.log 2>&1 || { tail -20 solver.log; exit 1; }
  echo "== $mesh, $n ranks"
  grep -E 'elements including halo|of the computational grid|Orthogonality Angle|Aspect Ratio\||Sub-Volume Ratio\|' solver.log
done
