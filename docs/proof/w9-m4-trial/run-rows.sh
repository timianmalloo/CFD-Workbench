#!/usr/bin/env bash
# Wave 9 M4 trial runner: serial OpenFOAM ESI v2512 meshing for trial 1 (S1, S2, S3) or trial 2 (T1).
# One process per step, one row after another; caps snappyHexMesh at 14 GB RSS and 8,000 s wall time
# with a real watchdog kill; records /usr/bin/time -v, every exit status, processor model, and uname -m.
set -u

usage() {
    echo "Usage: $0 [--trial 1|2] <work-dir>" >&2
    exit 2
}

TRIAL_NUM=""
WORK_ARG=""
while [ $# -gt 0 ]; do
    case "$1" in
        --trial|-t)
            [ $# -ge 2 ] || usage
            TRIAL_NUM="$2"
            shift 2
            ;;
        --trial=*)
            TRIAL_NUM="${1#--trial=}"
            shift
            ;;
        -h|--help)
            usage
            ;;
        -*)
            echo "run-rows: unknown option '$1'" >&2
            usage
            ;;
        *)
            if [ -z "$WORK_ARG" ]; then
                WORK_ARG="$1"
                shift
            else
                echo "run-rows: unexpected argument '$1'" >&2
                usage
            fi
            ;;
    esac
done

[ -n "$WORK_ARG" ] || usage
WORK_DIR="$(cd "$WORK_ARG" 2>/dev/null && pwd)" || { echo "run-rows: work directory '$WORK_ARG' not found" >&2; exit 2; }

if [ -z "$TRIAL_NUM" ]; then
    if [ -d "$WORK_DIR/T1" ] && [ ! -d "$WORK_DIR/S1" ]; then
        TRIAL_NUM="2"
    else
        TRIAL_NUM="1"
    fi
fi

case "$TRIAL_NUM" in
    1) ROWS=(S1 S2 S3) ;;
    2) ROWS=(T1) ;;
    *) echo "run-rows: unsupported trial '$TRIAL_NUM' (expected 1 or 2)" >&2; exit 2 ;;
esac

# Protocol caps for snappyHexMesh: 14 GB RSS (14,000,000 KiB = 14.0 GB, safely under 16 GB runner OOM) and 8,000 s wall.
MEM_CAP_KB="${M4_MEM_CAP_KB:-14000000}"
TIME_CAP_S="${M4_TIME_CAP_S:-8000}"
POLL_S="${M4_POLL_S:-0.5}"

# Locate OpenFOAM v2512 launcher (/usr/bin/openfoam2512 from dl.openfoam.com Debian package).
OF_MODE=""
if [ -x /usr/bin/openfoam2512 ]; then
    OF_MODE="wrapper"
elif command -v blockMesh >/dev/null 2>&1 && command -v snappyHexMesh >/dev/null 2>&1; then
    OF_MODE="direct"
elif [ -r /usr/lib/openfoam/openfoam2512/etc/bashrc ]; then
    # shellcheck disable=SC1091
    . /usr/lib/openfoam/openfoam2512/etc/bashrc
    OF_MODE="direct"
else
    echo "run-rows: OpenFOAM v2512 not found (/usr/bin/openfoam2512 or PATH)." >&2
    exit 1
fi

TIME_BIN="$(command -v /usr/bin/time || command -v gtime || true)"
if [ -z "$TIME_BIN" ]; then
    echo "run-rows: GNU /usr/bin/time is required for peak RSS measurement (time -v)." >&2
    exit 1
fi

detect_processor() {
    local cpu=""
    if [ -r /proc/cpuinfo ]; then
        cpu="$(awk -F: '/^model name[ \t]*:/ {gsub(/^[ \t]+/, "", $2); print $2; exit}' /proc/cpuinfo)"
    fi
    if [ -z "$cpu" ] && command -v lscpu >/dev/null 2>&1; then
        cpu="$(lscpu | awk -F: '/^Model name[ \t]*:/ {gsub(/^[ \t]+/, "", $2); print $2; exit}')"
    fi
    if [ -z "$cpu" ]; then
        cpu="$(uname -p 2>/dev/null || echo unknown)"
    fi
    printf '%s\n' "$cpu"
}

write_home_control_dict() {
    local home_dir="$1"
    local of_dir="$home_dir/.OpenFOAM/2512"
    mkdir -p "$of_dir"
    printf '%s\n' \
        'FoamFile' \
        '{' \
        '    version     2.0;' \
        '    format      ascii;' \
        '    class       dictionary;' \
        '    object      controlDict;' \
        '}' \
        '' \
        'InfoSwitches' \
        '{' \
        '    allowSystemOperations 0;' \
        '    allowSpaceInFileName 1;' \
        '}' \
        '' \
        'OptimisationSwitches' \
        '{' \
        '}' > "$of_dir/controlDict"
}

# Collect all descendant PIDs of a parent PID (breadth-first, excluding root).
descendant_pids() {
    local queue=("$1")
    local idx=0
    local pid child children
    while [ "$idx" -lt "${#queue[@]}" ]; do
        pid="${queue[$idx]}"
        idx=$((idx + 1))
        children="$(ps -o pid= --ppid "$pid" 2>/dev/null || true)"
        for child in $children; do
            queue+=("$child")
        done
    done
    local i
    for ((i = 1; i < ${#queue[@]}; i++)); do
        printf '%s\n' "${queue[$i]}"
    done
}

# Total resident set size (KiB) of all descendants of the GNU time wrapper PID.
tree_rss_kb() {
    local root="$1"
    local total=0 pid rss
    while read -r pid; do
        [ -n "$pid" ] || continue
        if [ -r "/proc/$pid/status" ]; then
            rss="$(awk '/^VmRSS:/ {print $2; exit}' "/proc/$pid/status" 2>/dev/null || echo 0)"
            total=$((total + ${rss:-0}))
        fi
    done < <(descendant_pids "$root")
    printf '%s\n' "$total"
}

# Terminate all descendants of the GNU time wrapper (so GNU time itself can reap and flush peak RSS to its -o file).
kill_descendants() {
    local root="$1"
    local pids
    pids="$(descendant_pids "$root" | tr '\n' ' ')"
    if [ -n "${pids// /}" ]; then
        # shellcheck disable=SC2086
        kill -TERM $pids 2>/dev/null || true
    fi
    sleep 3
    pids="$(descendant_pids "$root" | tr '\n' ' ')"
    if [ -n "${pids// /}" ]; then
        # shellcheck disable=SC2086
        kill -KILL $pids 2>/dev/null || true
    fi
}

# Run one OpenFOAM step serially with GNU time -v, optional RSS & wall caps.
# Args: <case_dir> <step_name> <mem_cap_kb_or_0> <time_cap_s_or_0> <app> [args...]
run_step() {
    local case_dir="$1" step="$2" mem_cap="$3" time_cap="$4" app="$5"
    shift 5
    local meta="$case_dir/meta"
    local home_dir="$case_dir/.home"
    local log_file="$case_dir/log.$step"
    local time_file="$meta/time.$step"
    local exit_file="$meta/exit.$step"
    local wall_file="$meta/wall_s.$step"
    local cap_file="$meta/cap.$step"

    mkdir -p "$meta"
    write_home_control_dict "$home_dir"

    local cmd=()
    if [ "$OF_MODE" = "wrapper" ]; then
        cmd=(/usr/bin/openfoam2512 "$app" "$@")
    else
        cmd=("$app" "$@")
    fi

    local t0 t1 wall cap_reason="none" rc=0
    t0="$(date +%s)"

    (
        cd "$case_dir" || exit 126
        exec /usr/bin/env \
            HOME="$home_dir" \
            LANG=C \
            OMP_NUM_THREADS=1 \
            OPENBLAS_NUM_THREADS=1 \
            "$TIME_BIN" -v -o "$time_file" "${cmd[@]}"
    ) > "$log_file" 2>&1 &
    local wrapper_pid=$!

    if [ "$mem_cap" -gt 0 ] || [ "$time_cap" -gt 0 ]; then
        while kill -0 "$wrapper_pid" 2>/dev/null; do
            local now elapsed rss_kb
            now="$(date +%s)"
            elapsed=$((now - t0))
            if [ "$mem_cap" -gt 0 ]; then
                rss_kb="$(tree_rss_kb "$wrapper_pid")"
                if [ "$rss_kb" -gt "$mem_cap" ]; then
                    cap_reason="memory"
                    printf 'cap-kill: %s exceeded RSS cap (%s KiB > %s KiB)\n' "$step" "$rss_kb" "$mem_cap" >> "$log_file"
                    kill_descendants "$wrapper_pid"
                    break
                fi
            fi
            if [ "$time_cap" -gt 0 ] && [ "$elapsed" -ge "$time_cap" ]; then
                cap_reason="time"
                printf 'cap-kill: %s exceeded wall time cap (%ss >= %ss)\n' "$step" "$elapsed" "$time_cap" >> "$log_file"
                kill_descendants "$wrapper_pid"
                break
            fi
            sleep "$POLL_S"
        done
    fi

    wait "$wrapper_pid"
    rc=$?
    t1="$(date +%s)"
    wall=$((t1 - t0))

    printf '%s\n' "$rc" > "$exit_file"
    printf '%s\n' "$wall" > "$wall_file"
    printf '%s\n' "$cap_reason" > "$cap_file"

    echo "  [$step] exit=$rc wall=${wall}s cap=$cap_reason"
    return "$rc"
}

CPU_MODEL="$(detect_processor)"
ARCH_NAME="$(uname -m)"

echo "=== W9 M4 run-rows.sh (trial=$TRIAL_NUM rows=${ROWS[*]}) ==="
echo "Host: cpu='$CPU_MODEL' arch='$ARCH_NAME' mem_cap_kb=$MEM_CAP_KB time_cap_s=$TIME_CAP_S"

for row in "${ROWS[@]}"; do
    case_dir="$WORK_DIR/$row"
    if [ ! -d "$case_dir" ]; then
        echo "run-rows: missing row directory '$case_dir'" >&2
        exit 1
    fi

    meta="$case_dir/meta"
    mkdir -p "$meta"
    printf '%s\n' "$CPU_MODEL" > "$meta/processor.txt"
    printf '%s\n' "$ARCH_NAME" > "$meta/uname-m.txt"
    printf '0\n' > "$meta/mesh_written.txt"
    printf 'none\n' > "$meta/cap.gate"

    echo "--- Row $row ---"

    if ! run_step "$case_dir" blockMesh 0 600 blockMesh -case "$case_dir"; then
        echo "Row $row stopped after blockMesh."
        continue
    fi

    if [ -f "$case_dir/system/surfaceFeatureExtractDict" ]; then
        if ! run_step "$case_dir" surfaceFeatureExtract 0 600 surfaceFeatureExtract -case "$case_dir"; then
            echo "Row $row stopped after surfaceFeatureExtract."
            continue
        fi
        if [ -f "$case_dir/constant/triSurface/wing_m.eMesh" ]; then
            wc -l "$case_dir/constant/triSurface/wing_m.eMesh" > "$meta/emesh-info.txt"
        fi
    fi

    if ! run_step "$case_dir" snappyHexMesh "$MEM_CAP_KB" "$TIME_CAP_S" snappyHexMesh -overwrite -case "$case_dir"; then
        echo "Row $row stopped after snappyHexMesh."
        continue
    fi

    # Confirm snappyHexMesh wrote a polyMesh carrying the 'wing' patch.
    if [ -f "$case_dir/constant/polyMesh/boundary" ] && grep -qE '^[[:space:]]+wing[[:space:]]*$' "$case_dir/constant/polyMesh/boundary"; then
        printf '1\n' > "$meta/mesh_written.txt"
        (
            cd "$case_dir" || exit 1
            sha256sum constant/polyMesh/points constant/polyMesh/faces constant/polyMesh/owner constant/polyMesh/neighbour constant/polyMesh/boundary > "$meta/mesh-hashes.sha256"
        )
    else
        echo "Row $row: snappyHexMesh exited 0 but no wing patch found in constant/polyMesh/boundary."
        continue
    fi

    # Run checkMesh exactly as LocalCfdRunSubstrate.CheckMeshAsync calls it.
    run_step "$case_dir" checkMesh 0 1800 checkMesh -allGeometry -allTopology -writeFields "(cellDeterminant)" -case "$case_dir" || true
done

echo "=== W9 M4 run-rows.sh finished ==="
