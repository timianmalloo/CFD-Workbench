#!/usr/bin/env bash
# Wave 9 M4 third-engine (Gmsh, Ruling 470) trial runner: serial Gmsh 4.12.1+ds1-1.1build2 + OpenFOAM ESI v2512
# gmshToFoam + tokenized boundary parser/patch-type fixer + checkMesh for rows G1 and G2 (or --row G1|G2),
# plus --dry-replay on a miniature 4-solid blunt mesh from the exact same writer BEFORE the real run,
# and --watch-gate for the memory/time-watched judge pass.
# Watches EVERY step with a 12.0 GiB RSS cap (12,582,912 KiB) and per-step wall caps; recognises the mesh ONLY
# through the C# OpenFOAM boundary dictionary parser (never an indent regex); keeps boundary.txt, checkMesh log,
# and worst-places files in every case.
set -u

usage() {
    echo "Usage:" >&2
    echo "  $0 [--row G1|G2] <work-dir> <prepare-bin>" >&2
    echo "  $0 --dry-replay <dry-dir> <prepare-bin>" >&2
    echo "  $0 --watch-gate <work-dir> <G1|G2> <prepare-bin>" >&2
    exit 2
}

# Memory cap on EVERY step: 12.0 GiB = 12,582,912 KiB (~12.88 GB), leaving ~3.6 GiB headroom on a 15.6 GiB usable runner.
MEM_CAP_KB="${M4_MEM_CAP_KB:-12582912}"
GMSH_TIME_CAP_S="${M4_GMSH_TIME_CAP_S:-7200}"
GTF_TIME_CAP_S="${M4_GTF_TIME_CAP_S:-1800}"
FIX_TIME_CAP_S="${M4_FIX_TIME_CAP_S:-300}"
CHECK_TIME_CAP_S="${M4_CHECK_TIME_CAP_S:-1800}"
GATE_TIME_CAP_S="${M4_GATE_TIME_CAP_S:-600}"
DRY_TIME_CAP_S="${M4_DRY_TIME_CAP_S:-120}"
POLL_S="${M4_POLL_S:-0.5}"
EXPECTED_GMSH_VERSION="4.12.1"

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

tree_rss_kb() {
    local root="$1"
    local total=0 pid rss
    if [ -r "/proc/$root/status" ]; then
        rss="$(awk '/^VmRSS:/ {print $2; exit}' "/proc/$root/status" 2>/dev/null || echo 0)"
        total=$((total + ${rss:-0}))
    fi
    while read -r pid; do
        [ -n "$pid" ] || continue
        if [ -r "/proc/$pid/status" ]; then
            rss="$(awk '/^VmRSS:/ {print $2; exit}' "/proc/$pid/status" 2>/dev/null || echo 0)"
            total=$((total + ${rss:-0}))
        fi
    done < <(descendant_pids "$root")
    printf '%s\n' "$total"
}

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

TIME_BIN="$(command -v /usr/bin/time || command -v gtime || true)"
if [ -z "$TIME_BIN" ]; then
    echo "run-gmsh: GNU /usr/bin/time is required for peak RSS measurement (time -v)." >&2
    exit 1
fi

resolve_abs_file() {
    local p="$1"
    local d b
    d="$(cd "$(dirname "$p")" 2>/dev/null && pwd)" || { echo "run-gmsh: cannot resolve path '$p'" >&2; exit 2; }
    b="$(basename "$p")"
    printf '%s/%s\n' "$d" "$b"
}

# Watch mode for the judging/gate step: enforces MEM_CAP_KB and GATE_TIME_CAP_S on `prepare judge --trial gmsh --row <row>`.
if [ "${1:-}" = "--watch-gate" ]; then
    [ $# -eq 4 ] || usage
    WORK_DIR="$(cd "$2" 2>/dev/null && pwd)" || { echo "run-gmsh: work directory '$2' not found" >&2; exit 2; }
    ROW="$3"
    PREP_BIN="$(resolve_abs_file "$4")"
    case "$ROW" in G1|G2) ;; *) echo "run-gmsh: invalid row '$ROW' (expected G1 or G2)" >&2; exit 2;; esac

    case_dir="$WORK_DIR/$ROW"
    meta="$case_dir/meta"
    mkdir -p "$meta"
    log_file="$WORK_DIR/judge.log"
    time_file="$meta/time.gate"
    exit_file="$meta/exit.gate"
    wall_file="$meta/wall_s.gate"
    cap_file="$meta/cap.gate"

    t0="$(date +%s)"
    cap_reason="none"
    (
        exec "$TIME_BIN" -v -o "$time_file" "$PREP_BIN" judge --trial gmsh --row "$ROW" "$WORK_DIR"
    ) > "$log_file" 2>&1 &
    wrapper_pid=$!

    while kill -0 "$wrapper_pid" 2>/dev/null; do
        now="$(date +%s)"
        elapsed=$((now - t0))
        rss_kb="$(tree_rss_kb "$wrapper_pid")"
        if [ "$MEM_CAP_KB" -gt 0 ] && [ "$rss_kb" -gt "$MEM_CAP_KB" ]; then
            cap_reason="memory"
            printf 'cap-kill: gate exceeded RSS cap (%s KiB > %s KiB)\n' "$rss_kb" "$MEM_CAP_KB" >> "$log_file"
            kill_descendants "$wrapper_pid"
            break
        fi
        if [ "$GATE_TIME_CAP_S" -gt 0 ] && [ "$elapsed" -ge "$GATE_TIME_CAP_S" ]; then
            cap_reason="time"
            printf 'cap-kill: gate exceeded wall time cap (%ss >= %ss)\n' "$elapsed" "$GATE_TIME_CAP_S" >> "$log_file"
            kill_descendants "$wrapper_pid"
            break
        fi
        sleep "$POLL_S"
    done

    wait "$wrapper_pid"
    rc=$?
    t1="$(date +%s)"
    wall=$((t1 - t0))

    printf '%s\n' "$rc" > "$exit_file"
    printf '%s\n' "$wall" > "$wall_file"
    printf '%s\n' "$cap_reason" > "$cap_file"
    cat "$log_file"
    echo "  [gate] exit=$rc wall=${wall}s cap=$cap_reason"

    if [ "$cap_reason" != "none" ]; then
        "$PREP_BIN" judge --trial gmsh --row "$ROW" "$WORK_DIR" > "$WORK_DIR/judge-cap.log" 2>&1
        judge_rc=$?
        cat "$WORK_DIR/judge-cap.log"
        cat "$WORK_DIR/judge-cap.log" >> "$log_file"
        rm -f "$WORK_DIR/judge-cap.log"
        exit "$judge_rc"
    fi
    exit "$rc"
fi

# Locate Gmsh (absolute path outside OpenFOAM wrapper, per ADR-0014 Security Note) and OpenFOAM v2512 launcher.
GMSH_BIN="${M4_GMSH_BIN:-/usr/bin/gmsh}"
if [ -z "${M4_GMSH_BIN:-}" ] && [ ! -x "$GMSH_BIN" ]; then
    GMSH_BIN="$(command -v gmsh || true)"
fi
if [ -z "$GMSH_BIN" ] || [ ! -x "$GMSH_BIN" ]; then
    echo "run-gmsh: STOP — Gmsh binary ('$GMSH_BIN') not found; stopping before meshing." >&2
    exit 1
fi

# Capture gmsh -info from both stdout and stderr, compare pinned version, and verify Hxt support.
gmsh_info="$("$GMSH_BIN" -info 2>&1)"
gmsh_info_rc=$?
if [ "$gmsh_info_rc" -ne 0 ]; then
    echo "run-gmsh: STOP — '$GMSH_BIN -info' exited $gmsh_info_rc; stopping before meshing." >&2
    printf '%s\n' "$gmsh_info" >&2
    exit "$gmsh_info_rc"
fi
gmsh_version="$(printf '%s\n' "$gmsh_info" | awk -F: '/^[[:space:]]*Version[[:space:]]*:/ {gsub(/^[[:space:]]+|[[:space:]]+$/, "", $2); print $2; exit}')"
if [ "$gmsh_version" != "$EXPECTED_GMSH_VERSION" ]; then
    echo "run-gmsh: STOP — '$GMSH_BIN -info' reported version '${gmsh_version:-<missing>}', expected pinned '$EXPECTED_GMSH_VERSION'; stopping before meshing." >&2
    exit 1
fi
if ! printf '%s\n' "$gmsh_info" | grep -Fq "Hxt"; then
    echo "run-gmsh: STOP — '$GMSH_BIN -info' lacks Hxt build option required for Mesh.Algorithm3D = 10; stopping before meshing." >&2
    exit 1
fi

OF_WRAPPER="${M4_OF_WRAPPER:-/usr/bin/openfoam2512}"
OF_MODE=""
if [ "${M4_OF_MODE:-}" = "direct" ]; then
    OF_MODE="direct"
elif [ -x "$OF_WRAPPER" ]; then
    OF_MODE="wrapper"
elif command -v gmshToFoam >/dev/null 2>&1 && command -v checkMesh >/dev/null 2>&1; then
    OF_MODE="direct"
elif [ -r /usr/lib/openfoam/openfoam2512/etc/bashrc ]; then
    # shellcheck disable=SC1091
    . /usr/lib/openfoam/openfoam2512/etc/bashrc
    OF_MODE="direct"
else
    echo "run-gmsh: OpenFOAM v2512 not found ($OF_WRAPPER or PATH)." >&2
    exit 1
fi

check_of_tool() {
    local tool="$1"
    if [ "$OF_MODE" = "wrapper" ]; then
        "$OF_WRAPPER" which "$tool" >/dev/null 2>&1
    else
        command -v "$tool" >/dev/null 2>&1
    fi
}

for req_tool in gmshToFoam checkMesh; do
    if ! check_of_tool "$req_tool"; then
        echo "run-gmsh: required OpenFOAM v2512 binary '$req_tool' is absent from this installation; stopping before meshing." >&2
        exit 1
    fi
done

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

# Run one watched step serially with GNU time -v, mandatory RSS & wall caps.
# Args: <case_dir> <step_name> <mem_cap_kb> <time_cap_s> <cmd...>
run_watched_cmd() {
    local case_dir="$1" step="$2" mem_cap="$3" time_cap="$4"
    shift 4
    local meta="$case_dir/meta"
    local home_dir="$case_dir/.home"
    local log_file="$case_dir/log.$step"
    local time_file="$meta/time.$step"
    local exit_file="$meta/exit.$step"
    local wall_file="$meta/wall_s.$step"
    local cap_file="$meta/cap.$step"

    mkdir -p "$meta"
    write_home_control_dict "$home_dir"

    local t0 t1 wall cap_reason="none" rc=0
    t0="$(date +%s)"

    (
        cd "$case_dir" || exit 126
        exec /usr/bin/env \
            HOME="$home_dir" \
            LANG=C \
            OMP_NUM_THREADS=1 \
            OPENBLAS_NUM_THREADS=1 \
            "$TIME_BIN" -v -o "$time_file" "$@"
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

run_of_step() {
    local case_dir="$1" step="$2" mem_cap="$3" time_cap="$4" app="$5"
    shift 5
    if [ "$OF_MODE" = "wrapper" ]; then
        run_watched_cmd "$case_dir" "$step" "$mem_cap" "$time_cap" "$OF_WRAPPER" "$app" "$@"
    else
        run_watched_cmd "$case_dir" "$step" "$mem_cap" "$time_cap" "$app" "$@"
    fi
}

# Execute the full Gmsh -> gmshToFoam -> tokenized boundary parser -> checkMesh pipeline on one case directory.
# Returns 0 only when every step including checkMesh exits 0; otherwise returns the failing step's non-zero exit status.
run_one_case() {
    local case_dir="$1" prep_bin="$2" gmsh_cap="$3" gtf_cap="$4" fix_cap="$5" check_cap="$6"
    local meta="$case_dir/meta"
    local rc=0
    mkdir -p "$meta" || return 1
    printf '%s\n' "$CPU_MODEL" > "$meta/processor.txt" || return 1
    printf '%s\n' "$ARCH_NAME" > "$meta/uname-m.txt" || return 1
    printf '0\n' > "$meta/mesh_written.txt" || return 1
    printf 'none\n' > "$meta/cap.gate" || return 1

    # 1. Gmsh serial 3D meshing to MSH 2.2 (metres via Mesh.ScalingFactor = 0.001 in wing.geo).
    run_watched_cmd "$case_dir" gmsh "$MEM_CAP_KB" "$gmsh_cap" \
        "$GMSH_BIN" -nt 1 "$case_dir/constant/triSurface/wing.geo" -3 -format msh22 -o "$case_dir/constant/wing.msh"
    rc=$?
    if [ "$rc" -ne 0 ]; then
        echo "  Case stopped after gmsh (exit=$rc)."
        return "$rc"
    fi
    if [ ! -s "$case_dir/log.gmsh" ] || [ ! -s "$case_dir/constant/wing.msh" ]; then
        echo "  Case: gmsh exited 0 but log.gmsh or constant/wing.msh is missing or empty."
        return 1
    fi

    # 2. Convert MSH 2.2 to OpenFOAM polyMesh via gmshToFoam.
    run_of_step "$case_dir" gmshToFoam "$MEM_CAP_KB" "$gtf_cap" \
        gmshToFoam -case "$case_dir" "$case_dir/constant/wing.msh"
    rc=$?
    if [ "$rc" -ne 0 ]; then
        echo "  Case stopped after gmshToFoam (exit=$rc)."
        return "$rc"
    fi

    # Keep raw boundary immediately if present so it is never lost even if parsing fails.
    if [ -f "$case_dir/constant/polyMesh/boundary" ]; then
        cp "$case_dir/constant/polyMesh/boundary" "$meta/boundary.raw.txt" || return 1
    fi

    # 3. Parse constant/polyMesh/boundary with the C# tokenized OpenFOAM parser (never an indent regex),
    # set wing=wall, symmetry=symmetry, farfield=patch, re-verify, and save meta/boundary.txt.
    run_watched_cmd "$case_dir" fixPatches "$MEM_CAP_KB" "$fix_cap" \
        "$prep_bin" fix-gmsh-patches "$case_dir"
    rc=$?
    if [ -f "$case_dir/log.fixPatches" ]; then
        cat "$case_dir/log.fixPatches"
    fi
    if [ "$rc" -ne 0 ]; then
        echo "  Case stopped: OpenFOAM boundary parser rejected constant/polyMesh/boundary (exit=$rc)."
        return "$rc"
    fi

    # Confirm all 5 polyMesh files exist and record hashes.
    for pf in points faces owner neighbour boundary; do
        if [ ! -s "$case_dir/constant/polyMesh/$pf" ]; then
            echo "  Case: missing or empty constant/polyMesh/$pf after gmshToFoam."
            return 1
        fi
    done

    printf '1\n' > "$meta/mesh_written.txt" || return 1
    (
        cd "$case_dir" || exit 1
        sha256sum constant/polyMesh/points constant/polyMesh/faces constant/polyMesh/owner constant/polyMesh/neighbour constant/polyMesh/boundary > "$meta/mesh-hashes.sha256"
    )
    rc=$?
    if [ "$rc" -ne 0 ]; then
        echo "  Case stopped: failed to hash polyMesh files (exit=$rc)."
        return "$rc"
    fi

    # 4. Run checkMesh identically to Trials 1, 2, and cfMesh.
    run_of_step "$case_dir" checkMesh "$MEM_CAP_KB" "$check_cap" \
        checkMesh -allGeometry -allTopology -writeFields "(cellDeterminant)" -case "$case_dir"
    rc=$?
    return "$rc"
}

CPU_MODEL="$(detect_processor)"
ARCH_NAME="$(uname -m)"

# Dry replay mode: run the exact same pipeline on a miniature 4-solid blunt mesh from the same writer BEFORE G1/G2.
# Every step's exit status is carried explicitly; any failure or unrecognised boundary ends the replay red.
if [ "${1:-}" = "--dry-replay" ]; then
    [ $# -eq 3 ] || usage
    DRY_DIR="$(cd "$2" 2>/dev/null && pwd)" || { echo "run-gmsh: dry-replay dir '$2' not found" >&2; exit 2; }
    PREP_BIN="$(resolve_abs_file "$3")"
    case_dir="$DRY_DIR/DRY"
    if [ ! -d "$case_dir" ]; then
        echo "run-gmsh: missing dry-replay case directory '$case_dir'" >&2
        exit 1
    fi
    echo "=== W9 M4 run-gmsh.sh --dry-replay ==="
    echo "Host: cpu='$CPU_MODEL' arch='$ARCH_NAME' gmsh='$GMSH_BIN' gmsh_version='$gmsh_version' mem_cap_kb=$MEM_CAP_KB"
    run_one_case "$case_dir" "$PREP_BIN" "$DRY_TIME_CAP_S" "$DRY_TIME_CAP_S" "$DRY_TIME_CAP_S" "$DRY_TIME_CAP_S"
    replay_rc=$?
    if [ "$replay_rc" -ne 0 ]; then
        echo "DRY REPLAY FAILED: pipeline step exited $replay_rc before real trial rows." >&2
        exit "$replay_rc"
    fi
    for step in gmsh gmshToFoam fixPatches checkMesh; do
        step_rc="$(cat "$case_dir/meta/exit.$step" 2>/dev/null || echo 1)"
        if [ "$step_rc" != "0" ]; then
            echo "DRY REPLAY FAILED: step '$step' recorded exit=$step_rc." >&2
            exit 1
        fi
    done
    run_watched_cmd "$case_dir" verifyBoundary "$MEM_CAP_KB" "$DRY_TIME_CAP_S" \
        "$PREP_BIN" verify-boundary "$case_dir"
    vb_rc=$?
    if [ -f "$case_dir/log.verifyBoundary" ]; then
        cat "$case_dir/log.verifyBoundary"
    fi
    if [ "$vb_rc" -ne 0 ]; then
        echo "DRY REPLAY FAILED: verify-boundary rejected constant/polyMesh/boundary (exit=$vb_rc)." >&2
        exit "$vb_rc"
    fi
    if [ ! -s "$case_dir/log.checkMesh" ] || [ ! -s "$case_dir/0/cellDeterminant" ]; then
        echo "DRY REPLAY FAILED: missing log.checkMesh or 0/cellDeterminant." >&2
        exit 1
    fi
    echo "=== DRY REPLAY PASSED: gmsh -> gmshToFoam -> boundary parser -> checkMesh -> verify-boundary verified on shared writer ==="
    exit 0
fi

WORK_ARG=""
PREP_ARG=""
ROW_ARG=""
while [ $# -gt 0 ]; do
    case "$1" in
        -h|--help)
            usage
            ;;
        --row|-r)
            [ $# -ge 2 ] || usage
            ROW_ARG="$2"
            shift 2
            ;;
        --row=*)
            ROW_ARG="${1#--row=}"
            shift
            ;;
        -*)
            echo "run-gmsh: unknown option '$1'" >&2
            usage
            ;;
        *)
            if [ -z "$WORK_ARG" ]; then
                WORK_ARG="$1"
                shift
            elif [ -z "$PREP_ARG" ]; then
                PREP_ARG="$1"
                shift
            else
                echo "run-gmsh: unexpected argument '$1'" >&2
                usage
            fi
            ;;
    esac
done

[ -n "$WORK_ARG" ] && [ -n "$PREP_ARG" ] || usage
WORK_DIR="$(cd "$WORK_ARG" 2>/dev/null && pwd)" || { echo "run-gmsh: work directory '$WORK_ARG' not found" >&2; exit 2; }
PREP_BIN="$(resolve_abs_file "$PREP_ARG")"

if [ -n "$ROW_ARG" ]; then
    case "$ROW_ARG" in
        G1|G2) ROWS=("$ROW_ARG") ;;
        *) echo "run-gmsh: invalid --row '$ROW_ARG' (expected G1 or G2)" >&2; exit 2 ;;
    esac
else
    ROWS=(G1 G2)
fi

echo "=== W9 M4 run-gmsh.sh (rows=${ROWS[*]}) ==="
echo "Host: cpu='$CPU_MODEL' arch='$ARCH_NAME' gmsh='$GMSH_BIN' mem_cap_kb=$MEM_CAP_KB gmsh_cap_s=$GMSH_TIME_CAP_S gtf_cap_s=$GTF_TIME_CAP_S check_cap_s=$CHECK_TIME_CAP_S"

for row in "${ROWS[@]}"; do
    case_dir="$WORK_DIR/$row"
    if [ ! -d "$case_dir" ]; then
        echo "run-gmsh: missing row directory '$case_dir'" >&2
        exit 1
    fi
    echo "--- Row $row ---"
    run_one_case "$case_dir" "$PREP_BIN" "$GMSH_TIME_CAP_S" "$GTF_TIME_CAP_S" "$FIX_TIME_CAP_S" "$CHECK_TIME_CAP_S"
    row_rc=$?
    if [ "$row_rc" -ne 0 ]; then
        echo "  Row $row ended with step exit=$row_rc (retained for judge classification)."
    fi
done

echo "=== W9 M4 run-gmsh.sh finished ==="
