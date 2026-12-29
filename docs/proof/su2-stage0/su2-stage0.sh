#!/usr/bin/env bash
# SU2 stage 0 spike (FR-228, Ruling 374 option A). Off-product: nothing here is a wing result or a speed claim.
# Run inside the WSL distro cfdw-openfoam2512-arm64, from the repository root:
#   wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec bash docs/proof/su2-stage0/su2-stage0.sh <fetch|a|b|c>
# fetch  downloads only (no compile, no solver, nothing installed, no apt source changed)
# a      OpenFOAM v2512 stock adjoint tutorial (solver load)
# b      one SU2 v8.5.0 build attempt with AD (compile load)
# c      one stock SU2 incompressible RANS SA adjoint case (solver load; needs b)
set -eo pipefail

W=${W:-/var/tmp/cfdw-xs-r1}
LOGS=$W/logs
SU2_TAG=v8.5.0
OF_VERSION=2512.0-2
OF_TUT=$W/of-tut/usr/lib/openfoam/openfoam2512/tutorials
OF_CASE=incompressible/adjointOptimisationFoam/shapeOptimisation/sbend/turbulent/SA/primalAdjoint
SU2_CASE=disc_adj_incomp_rans/naca0012
SU2_CFG=turb_naca0012_sa.cfg
export OMPI_ALLOW_RUN_AS_ROOT=1 OMPI_ALLOW_RUN_AS_ROOT_CONFIRM=1
mkdir -p "$LOGS"

# Peak of the summed resident set of every process whose executable is $1, sampled once a second.
peak_rss_kb() {
    local name=$1 watched=$2 out=$3 now peak=0
    while kill -0 "$watched" 2>/dev/null; do
        now=$(ps -eo rss=,args= | awk -v n="$name" '{ split($2, p, "/"); if (p[length(p)] == n) s += $1 } END { print s + 0 }')
        if [ "$now" -gt "$peak" ]; then peak=$now; echo "$peak" > "$out"; fi
        sleep 1
    done
}

# timed <label> <solver executable name> <time limit> <command...>
timed() {
    local label=$1 solver=$2 limit=$3 status=0 pid
    shift 3
    echo "Not recorded" > "$LOGS/$label.peak-rss-kb"
    /usr/bin/time -v -o "$LOGS/$label.time" timeout "$limit" "$@" > "$LOGS/$label.log" 2>&1 &
    pid=$!
    peak_rss_kb "$solver" "$pid" "$LOGS/$label.peak-rss-kb"
    wait "$pid" || status=$?
    echo "$label: exit $status"
    grep -E "Elapsed \(wall clock\)|Maximum resident set size" "$LOGS/$label.time" || echo "time: Not recorded"
    echo "peak summed RSS of $solver, KiB: $(cat "$LOGS/$label.peak-rss-kb")"
    return "$status"
}

fetch() {
    mkdir -p "$W/deb"
    if [ ! -d "$OF_TUT" ]; then
        (cd "$W/deb" && apt-get download "openfoam2512-tutorials=$OF_VERSION")
        sha256sum "$W"/deb/*.deb
        dpkg-deb -x "$W"/deb/openfoam2512-tutorials_*.deb "$W/of-tut"
    fi
    [ -d "$W/SU2" ] || git clone -q --depth 1 --branch "$SU2_TAG" https://github.com/su2code/SU2.git "$W/SU2"
    git -C "$W/SU2" submodule update --init --recursive
    if [ ! -d "$W/TestCases" ]; then
        git clone -q --depth 1 --filter=blob:none --sparse --branch "$SU2_TAG" https://github.com/su2code/TestCases.git "$W/TestCases"
    fi
    git -C "$W/TestCases" sparse-checkout set "$SU2_CASE"
    echo "SU2 $(git -C "$W/SU2" rev-parse HEAD)"
    echo "TestCases $(git -C "$W/TestCases" rev-parse HEAD)"
}

part_a() {
    # shellcheck disable=SC1091
    set +e; . /usr/lib/openfoam/openfoam2512/etc/bashrc; set -e
    export FOAM_TUTORIALS=$OF_TUT
    command -v adjointOptimisationFoam
    rm -rf "$W/run-of"
    cp -r "$OF_TUT/$OF_CASE" "$W/run-of"
    local status=0
    (cd "$W/run-of" && timed openfoam-adjoint adjointOptimisationFoam 3600 ./Allrun) || status=$?
    local log=$W/run-of/log.adjointOptimisationFoam
    grep -m1 -E "^nProcs" "$log" || true
    grep -m1 -E "cells:" "$W/run-of/log.decomposePar" || true
    grep -c "FOAM FATAL" "$log" || true
    grep -E "solution converged|converged in|^End" "$log" | tail -6 || true
    tail -15 "$log"
    return "$status"
}

part_b() {
    cd "$W/SU2"
    git rev-parse HEAD
    git status --short --untracked-files=no
    echo "configure: ./meson.py setup build -Denable-autodiff=true --prefix=<scratch>/su2-install"
    timed su2-configure cc1plus 1800 ./meson.py setup build -Denable-autodiff=true --prefix="$W/su2-install" ||
        { grep -m5 -iE "error" "$LOGS/su2-configure.log"; return 1; }
    timed su2-build cc1plus 10800 ./ninja -C build -j"${JOBS:-8}" install ||
        { grep -m5 -E "error:|fatal error|FAILED|Error" "$LOGS/su2-build.log"; return 1; }
    ls -l "$W/su2-install/bin"
}

part_c() {
    local solver=$W/su2-install/bin/SU2_CFD_AD
    [ -x "$solver" ] || { echo "Not run: B did not build SU2_CFD_AD"; return 1; }
    rm -rf "$W/run-su2"
    cp -r "$W/TestCases/$SU2_CASE" "$W/run-su2"
    cp "$W/SU2/TestCases/$SU2_CASE/$SU2_CFG" "$W/run-su2/"
    grep -E "^(NPOIN|NELEM)=" "$W"/run-su2/*.su2
    local status=0
    (cd "$W/run-su2" && timed su2-adjoint SU2_CFD_AD 3600 mpirun -n "${RANKS:-4}" "$solver" "$SU2_CFG") || status=$?
    tail -25 "$LOGS/su2-adjoint.log"
    return "$status"
}

case ${1:-} in
    fetch) fetch ;;
    a) part_a ;;
    b) part_b ;;
    c) part_c ;;
    *) echo "usage: $0 fetch|a|b|c" >&2; exit 2 ;;
esac
