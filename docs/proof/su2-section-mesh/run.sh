#!/usr/bin/env bash
# From the worktree root in the distribution of the app that holds OpenFOAM and stage 0 (cfdw-openfoam2512-arm64), on the mounted Windows drive.
# No builds, installers or fallback solver. One rank: Open MPI 4.1.6 stops in MPI_Win_create unless osc is pt2pt.
set -eo pipefail
proof=docs/proof/su2-section-mesh
tool=$proof/section.py
cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
stage=/var/tmp/cfdw-xs-r1
solver=$stage/su2-install/bin/SU2_CFD
pin=12eb826f049ef7f67df974dfcb44cf36ee07c0f8
shared=/mnt/d/Projects/CFD-Workbench/.tmp-cfd

stop() { echo "not run: $*" >&2; exit 3; }
join_clear() {
    [[ -d $shared && -x $shared ]] || stop "cannot inspect the shared join directory"
    for flag in JOIN-HOLD JOIN-PENDING; do
        [[ ! -e $shared/$flag && ! -L $shared/$flag ]] || stop "$flag exists"
    done
}

[[ -f $tool ]] || stop "run from the worktree root"
command -v py.exe >/dev/null || stop "need Windows py.exe through WSL interop"
py.exe -3.15 -B "$tool" --self-test
[[ -f $cli ]] || stop "need a prebuilt Release CLI in this worktree"
[[ -f /usr/lib/openfoam/openfoam2512/etc/bashrc ]] || stop "OpenFOAM v2512 missing"
# OpenFOAM's shell setup includes optional probes.
set +e
. /usr/lib/openfoam/openfoam2512/etc/bashrc
set -eu
command -v blockMesh >/dev/null || stop "blockMesh missing"
[[ ${WM_PROJECT_VERSION:-} == v2512 || ${WM_PROJECT_VERSION:-} == 2512 ]] || stop "wrong OpenFOAM"
export OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MKL_NUM_THREADS=1
join_clear
mkdir -p .tmp-cfd
work=$(mktemp -d .tmp-cfd/su2-r1.XXXXXXXX)
echo "Scratch $work"
"$cli" cfd-run emit example --backend openfoam --section root --speed 7 --alpha 3 \
    --water salt --water-temp 15 --out "$work/foam" --json
[[ -s $work/foam/system/blockMeshDict ]] || stop "missing section dictionary"
join_clear
blockMesh -case "$work/foam" >/dev/null
py.exe -3.15 -B "$tool" root "$work/foam/constant/polyMesh" "$work/section.su2"
cp "$proof/section.cfg" "$work/"
cd "$work"
# Keep names relative and cover any additional files written by blockMesh.
shopt -s globstar
for file in foam/**/* section.su2 section.cfg; do
    if [[ -f $file ]]; then sha256sum "$file"; fi
done > SHA256SUMS
cat SHA256SUMS

[[ -x $solver ]] || stop "checks 4 and 5 need stage 0 SU2_CFD"
[[ $(git -C "$stage/SU2" rev-parse HEAD) == "$pin" ]] || stop "stage 0 source pin differs"
echo "SU2 v8.5.0 $pin"
sha256sum "$solver"
join_clear
status=0
output=$(OMPI_ALLOW_RUN_AS_ROOT=1 OMPI_ALLOW_RUN_AS_ROOT_CONFIRM=1 mpirun -n 1 --mca osc pt2pt "$solver" section.cfg 2>&1) || status=$?
echo "SU2 exit $status"
# Keep only the angle diagnostic on disk. Verify the running binary too.
while IFS= read -r line; do
    if [[ $line == *"Angle of attack (deg):"* ]]; then printf '%s\n' "$line"; fi
done <<< "$output" > su2.log
cat su2.log
for file in su2.log history.csv restart*.dat; do
    if [[ -f $file ]]; then sha256sum "$file" >> SHA256SUMS; fi
done
if (( status != 0 )); then
    printf '%s\n' "$output" >&2
fi
[[ $output == *'Release 8.5.0 "Harrier"'* ]] || { echo "FAIL missing SU2 v8.5.0 banner" >&2; exit 1; }
cd ../..
py.exe -3.15 -B "$tool" result "$work" "$status"
