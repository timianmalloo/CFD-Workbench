#!/usr/bin/env bash
# SU2 stage 0 spike (FR-228, Ruling 374 option A, Ruling 382 D3). Off-product: nothing here is a wing result or a
# speed claim. Run inside the WSL distro cfdw-openfoam2512-arm64, from the repository root:
#   wsl -d cfdw-openfoam2512-arm64 --cd <repo> --exec bash docs/proof/su2-stage0/su2-stage0.sh <verb>
# fetch  downloads only (no compile, no solver, nothing installed, no apt source changed); outside the time box
# a      OpenFOAM v2512 stock adjoint tutorial (solver load)
# b      one SU2 v8.5.0 build attempt with AD (compile load); one retry only, after a tool is put in <scratch>/tools
# c      the ruled SU2 incompressible RANS SA adjoint regression case (solver load; needs b)
# check  validates the note's four answers, bounds, seconds used and the figures in run-extract.txt: check [note] [extract]
# selftest  runs the guards of cell and check on stub input (no solver, no compile, no scratch folder)
# pkg <name> | regime <cfg> | match <log> | pin <name> <value> | cell <csv> <column> <first|last> | stub <seconds>
#        run one guard alone (no solver, no compile)
set -eo pipefail

W=${W:-/var/tmp/cfdw-xs-r1}
LOGS=$W/logs
NOTE=$(dirname "$0")/README.md
EXTRACT=$(dirname "$0")/run-extract.txt
SU2_TAG=v8.5.0
# What the run of 2026-12-29 fetched; fetch fails on anything else.
SU2_COMMIT=12eb826f049ef7f67df974dfcb44cf36ee07c0f8
TESTCASES_COMMIT=790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f
OF_PKG_SHA256=4c87494c17a1381853af8a828e8df3a741d9cde5e06bb0212f3fc6940d889473
OF_VERSION=2512.0-2
OF_PKG=openfoam2512-tutorials
OF_TUT=$W/of-tut/usr/lib/openfoam/openfoam2512/tutorials
OF_CASE=incompressible/adjointOptimisationFoam/shapeOptimisation/sbend/turbulent/SA/primalAdjoint
SU2_CASE=disc_adj_incomp_rans/naca0012
SU2_CFG=turb_naca0012_sa.cfg
# Upstream's values for this case at iteration 10 on aarch64 (TestCases/parallel_regression_AD.py, 2 ranks, tol 1e-5).
SU2_REFERENCE="10.000000 -3.846020 -1.023517 0.000000"

# One box for every timed step (Ruling 374 D3). The environment can lower it, never raise it.
# simplify: a script that is killed outright does not charge its running step; add its seconds to the ledger by hand.
BOX=14400
if [[ ${SU2_STAGE0_BOX:-} =~ ^[0-9]+$ ]] && ((SU2_STAGE0_BOX < BOX)); then BOX=$SU2_STAGE0_BOX; fi
LEDGER=$W/time-box.used

export OMPI_ALLOW_RUN_AS_ROOT=1 OMPI_ALLOW_RUN_AS_ROOT_CONFIRM=1

used() { cat "$LEDGER" 2>/dev/null || echo 0; }

# Peak of the summed resident set of every process whose executable is $1, sampled once a second.
peak_rss_kb() {
    local name=$1 watched=$2 out=$3 now peak=0
    while kill -0 "$watched" 2>/dev/null; do
        now=$(ps -eo rss=,args= | awk -v n="$name" '{ split($2, p, "/"); if (p[length(p)] == n) s += $1 } END { print s + 0 }')
        if [ "$now" -gt "$peak" ]; then peak=$now; echo "$peak" > "$out"; fi
        sleep 1
    done
}

# timed <label> <solver executable name> <time limit, s> <command...>
timed() {
    local label=$1 solver=$2 limit=$3 status=0 pid start remain
    shift 3
    remain=$((BOX - $(used)))
    if ((remain <= 0)); then
        echo "$label: Not run: time box (used $(used) of $BOX s)"
        return 3
    fi
    ((limit <= remain)) || limit=$remain
    mkdir -p "$LOGS"
    echo "Not recorded" > "$LOGS/$label.peak-rss-kb"
    start=$(date +%s%3N)
    /usr/bin/time -v -o "$LOGS/$label.time" timeout -k 30 "$limit" "$@" > "$LOGS/$label.log" 2>&1 &
    pid=$!
    peak_rss_kb "$solver" "$pid" "$LOGS/$label.peak-rss-kb"
    wait "$pid" || status=$?
    echo $(($(used) + ($(date +%s%3N) - start + 999) / 1000)) > "$LEDGER"
    echo "$label: exit $status, limit $limit s, box used $(used) of $BOX s"
    grep -E "Elapsed \(wall clock\)|Maximum resident set size" "$LOGS/$label.time" || echo "time: Not recorded"
    echo "peak summed RSS of $solver, KiB: $(cat "$LOGS/$label.peak-rss-kb")"
    return "$status"
}

# The tutorials are unpacked in scratch only: the distro's package state must not have them.
not_installed() {
    local state
    state=$(dpkg-query -W -f='${db:Status-Status}' "$1" 2>/dev/null) || state=not-installed
    echo "package state of $1: $state"
    if [ "$state" = installed ]; then echo "FAIL: $1 is installed"; return 1; fi
}

regime() {
    local key want line bad=0
    for key in SOLVER=INC_RANS KIND_TURB_MODEL=SA MATH_PROBLEM=DISCRETE_ADJOINT; do
        want=${key#*=}
        key=${key%=*}
        line=$(grep -E "^$key *=" "$1" | tr -d '\r') || line="$key= (absent)"
        echo "$line"
        [ "$(echo "${line#*=}" | tr -d ' ')" = "$want" ] || bad=1
    done
    if ((bad)); then echo "Not run: not the ruled regime"; return 1; fi
}

# pin <su2|testcases|tutorials> <value>
pin() {
    local want
    case $1 in
        su2) want=$SU2_COMMIT ;;
        testcases) want=$TESTCASES_COMMIT ;;
        tutorials) want=$OF_PKG_SHA256 ;;
        *) echo "FAIL: no recorded value for $1"; return 1 ;;
    esac
    if [ "$2" != "$want" ]; then echo "FAIL: $1 is $2; recorded $want"; return 1; fi
}

fetch() {
    mkdir -p "$W/deb"
    if [ ! -d "$OF_TUT" ]; then
        (cd "$W/deb" && apt-get download "$OF_PKG=$OF_VERSION")
        dpkg-deb -x "$W"/deb/"$OF_PKG"_*.deb "$W/of-tut"
    fi
    sha256sum "$W"/deb/*.deb
    pin tutorials "$(sha256sum "$W"/deb/*.deb | awk '{ print $1 }')"
    [ -d "$W/SU2" ] || git clone -q --depth 1 --branch "$SU2_TAG" https://github.com/su2code/SU2.git "$W/SU2"
    pin su2 "$(git -C "$W/SU2" rev-parse HEAD)"
    git -C "$W/SU2" submodule update --init --recursive
    if [ ! -d "$W/TestCases" ]; then
        git clone -q --depth 1 --filter=blob:none --sparse --branch "$SU2_TAG" https://github.com/su2code/TestCases.git "$W/TestCases"
    fi
    git -C "$W/TestCases" sparse-checkout set "$SU2_CASE"
    pin testcases "$(git -C "$W/TestCases" rev-parse HEAD)"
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
    tail -15 "$log" || true
    not_installed "$OF_PKG" || status=1
    return "$status"
}

part_b() {
    local attempt status=0
    attempt=$(($(cat "$W/b-attempts" 2>/dev/null || echo 0) + 1))
    if ((attempt > 2)) || { ((attempt == 2)) && [ ! -d "$W/tools/bin" ]; }; then
        echo "Not run: one build attempt stands (a retry needs the absent tool under <scratch>/tools/bin)"
        return 1
    fi
    if (($(used) >= BOX)); then echo "Not run: time box (used $(used) of $BOX s)"; return 3; fi
    echo "$attempt" > "$W/b-attempts"
    export PATH=$W/tools/bin:$PATH
    cd "$W/SU2"
    git rev-parse HEAD
    git status --short --untracked-files=no
    rm -rf build
    echo "attempt $attempt; configure: ./meson.py setup build -Denable-autodiff=true --prefix=<scratch>/su2-install"
    timed "su2-configure-$attempt" cc1plus 1800 ./meson.py setup build -Denable-autodiff=true --prefix="$W/su2-install" || status=$?
    if ((status == 0)); then
        timed "su2-build-$attempt" cc1plus 10800 ./ninja -C build -j"${JOBS:-8}" install || status=$?
    fi
    if ((status != 0)); then
        grep -h -m8 -E "error:|fatal error|ERROR|not found|FAILED" "$LOGS"/su2-*-"$attempt".log || true
        return "$status"
    fi
    ls -l "$W/su2-install/bin"
}

# history_cell <csv> <column name> <first|last>
history_cell() {
    [ -f "$1" ] || { echo "Not recorded"; return 0; }
    awk -F, -v want="$2" -v which="$3" '
        { gsub(/["\r ]/, "") }
        NR == 1 { for (i = 1; i <= NF; i++) if ($i == want) c = i; next }
        c { if (first == "") first = $c; last = $c }
        END { v = which == "first" ? first : last; print v == "" ? "Not recorded" : v }' "$1" 2>/dev/null ||
        echo "Not recorded"
}

terminal_state() {
    local status=$1 log=$2 iteration=$3
    if ((status == 124)); then
        echo "terminal state: stopped by the time limit at iteration $iteration"
    elif ((status == 0)) && grep -q "All convergence criteria satisfied." "$log"; then
        echo "terminal state: converged by the case's own criterion"
    else
        echo "terminal state: failed (exit $status), last log lines:"
        tail -10 "$log"
    fi
}

copy_su2_case() {
    rm -rf "$1"
    cp -r "$W/TestCases/$SU2_CASE" "$1"
    cp "$W/SU2/TestCases/$SU2_CASE/$SU2_CFG" "$1/"
}

# The case as upstream's harness runs it: ITER set to test_iter + 1 in the copied cfg, 2 ranks.
reference() {
    local status=0 got
    copy_su2_case "$W/run-su2-ref"
    sed -i -E 's/^ITER *=.*/ITER= 11/' "$W/run-su2-ref/$SU2_CFG"
    (cd "$W/run-su2-ref" && timed su2-reference SU2_CFD_AD 1600 mpirun -n 2 "$1" "$SU2_CFG") || status=$?
    if ((status != 0)); then echo "upstream reference: Not recorded"; return 0; fi
    reference_match "$LOGS/su2-reference.log"
}

# Compares the iteration 10 screen row (its four columns, the iteration number first) with upstream's values.
reference_match() {
    local got
    got=$(awk -F'|' 'NF == 6 && $2 ~ /^ *10 *$/ { print $2 + 0, $3 + 0, $4 + 0, $5 + 0; exit }' "$1" 2>/dev/null) || got=
    if [ -z "$got" ]; then echo "upstream reference: Not recorded"; return 0; fi
    echo "$got" | awk -v ref="$SU2_REFERENCE" '{ split(ref, r, " "); m = "match"
        for (i = 1; i <= 4; i++) { d = $i - r[i]; if (d < 0) d = -d; if (d > 0.00001) m = "differ" }
        print "upstream reference: " m "; got " $0 "; upstream " ref }'
}

part_c() {
    local solver=$W/su2-install/bin/SU2_CFD_AD ranks=${RANKS:-4} status=0 history rss nodes
    copy_su2_case "$W/run-su2"
    regime "$W/run-su2/$SU2_CFG" || return 1
    [ -x "$solver" ] || { echo "Not run: B did not build SU2_CFD_AD"; return 1; }
    echo "case: $SU2_CASE/$SU2_CFG (upstream regression case), ranks $ranks"
    echo "SU2 $(git -C "$W/SU2" rev-parse HEAD), TestCases $(git -C "$W/TestCases" rev-parse HEAD)"
    echo "primal solution: read from the case folder, not computed here"
    sha256sum "$W/run-su2/solution_flow_sa.dat"
    grep -E "^(NPOIN|NELEM)=" "$W"/run-su2/*.su2
    (cd "$W/run-su2" && timed su2-adjoint SU2_CFD_AD 3600 mpirun -n "$ranks" "$solver" "$SU2_CFG") || status=$?
    ((status != 3)) || return 3
    history=$(ls "$W"/run-su2/history*.csv 2>/dev/null | head -1) || history=
    echo "iterations reached (history Inner_Iter): $(history_cell "$history" Inner_Iter last)"
    echo "adjoint residual rms[A_P] first: $(history_cell "$history" 'rms[A_P]' first)"
    echo "adjoint residual rms[A_P] last: $(history_cell "$history" 'rms[A_P]' last)"
    terminal_state "$status" "$LOGS/su2-adjoint.log" "$(history_cell "$history" Inner_Iter last)"
    rss=$(cat "$LOGS/su2-adjoint.peak-rss-kb")
    nodes=$(grep -h -m1 -E "^NPOIN=" "$W"/run-su2/*.su2 | tr -dc 0-9)
    if [[ $rss =~ ^[0-9]+$ ]]; then
        awk -v k="$rss" -v n="$nodes" 'BEGIN { printf "memory per node: %d KiB peak summed RSS / %d NPOIN = %.2f KiB\n", k, n, k / n }'
    else
        echo "memory per node: Not recorded"
    fi
    reference "$solver"
    return "$status"
}

# extract_value <extract> <key>: the text after "key: ", or Not recorded
extract_value() { sed -n "s/^$2: //p" "$1" 2>/dev/null | tr -d "\r" | grep . || echo "Not recorded"; }

# The figures of the note that come from the run's own files equal the committed extract, or read "not checked".
figures() {
    local note=$1 extract=$2 bad=0 csv label want row
    csv=$(mktemp)
    { extract_value "$extract" "history header"; extract_value "$extract" "history first row"
      extract_value "$extract" "history last row"; } > "$csv"
    while IFS='~' read -r label row want; do
        row=$(grep -m1 -F "| $row |" "$note") || row=
        if [[ $row == *"$label not checked"* ]]; then echo "$label: not checked"
        elif [[ $want == *"Not recorded"* || $row != *"$label $want"* ]]; then
            echo "FAIL: the note's \"$label\" is not the extract's: $want"; bad=1
        fi
    done <<< "history \`Inner_Iter\`~Iterations reached~$(history_cell "$csv" Inner_Iter last),
\`rms[A_P]\` (log10):~Adjoint residual, first and last~$(history_cell "$csv" 'rms[A_P]' first), then $(history_cell "$csv" 'rms[A_P]' last).
\`rms[A_nu]\`, ended at~Adjoint residual, first and last~$(history_cell "$csv" 'rms[A_nu]' last) (log10)
the peak came~Memory per node~$(extract_value "$extract" "peak before end, s") s before the end"
    rm -f "$csv"
    return "$bad"
}

check() {
    local status=0
    awk '
        { sub(/\r$/, "") }
        /^# SU2 stage 0/ { heading = 1; next }
        heading && !started && NF { started = 1
            if (index($0, "**Bounds (Ruling 374 D3).**") == 1) inbounds = 1 }
        inbounds && !NF { inbounds = 0 }
        inbounds { bounds = bounds " " $0 }
        /^\| (Does the OpenFOAM adjoint|Does SU2 with AD|Does the SU2 adjoint|What is the memory)/ {
            split($0, f, "|"); q = f[2]; a = f[3]; e = f[4]
            gsub(/^ +| +$/, "", q); gsub(/^ +| +$/, "", a); rows++; seen[q]++
            if (a !~ /^(yes|no|Not recorded(: .+)?)$/) { print "FAIL: answer is not yes, no or Not recorded: " q; bad = 1 }
            else if (a ~ /^(yes|no)$/) {
                # Even parts are the code spans; the text after a log name, up to the next span, holds its exit code.
                logs = 0; parts = split(e, s, "`")
                for (i = 2; i <= parts; i += 2) if (s[i] ~ /\.log$/) { logs++
                    if (s[i + 1] !~ /exit [0-9]+/) { print "FAIL: no exit code for " s[i] ": " q; bad = 1 } }
                if (!logs) { print "FAIL: no log and exit code: " q; bad = 1 }
            }
            if (a == "yes" && e ~ /exit 0*[1-9]/) { print "FAIL: yes beside a failed exit code: " q; bad = 1 }
        }
        END {
            for (q in seen) distinct++
            if (rows != 4 || distinct != 4) { print "FAIL: expected the four answer rows, found " rows + 0; bad = 1 }
            if (bounds !~ /wing result/ || bounds !~ /speed claim/ || bounds !~ /backend/) {
                print "FAIL: the bounds are not in the first lines of the note"; bad = 1 }
            exit bad
        }' "$1" || status=1
    figures "$1" "$2" || status=1
    echo "seconds used: $(cat "$LEDGER" 2>/dev/null || echo "Not recorded") of $BOX"
    if ((status == 0)); then echo "check: ok"; fi
    return "$status"
}

# expect <name> <wanted exit> <wanted text> <command...>
expect() {
    local name=$1 want=$2 text=$3 got status=0
    shift 3
    got=$("$@" 2>&1) || status=$?
    if ((status == want)) && [[ $got == *"$text"* ]]; then echo "PASS: $name"; return 0; fi
    echo "FAIL: $name: exit $status, wanted $want with \"$text\"; got: $got"
    return 1
}

selftest() {
    local bad=0 tmp
    tmp=$(mktemp -d)
    # Standard input stays open and sends nothing: without the guard in history_cell awk waits here, and exit 124 is the red.
    expect "a missing history reads Not recorded with standard input open" 0 "Not recorded" \
        timeout 5 bash "$0" cell "" Inner_Iter last < <(exec sleep 8) || bad=1
    sed 's/`su2-build-1.log`, exit 0/`su2-build-1.log`/' "$NOTE" > "$tmp/no-code.md"
    expect "a yes whose second log names no exit code fails" 1 "no exit code for su2-build-1.log: Does SU2 with AD build here?" \
        bash "$0" check "$tmp/no-code.md" "$EXTRACT" || bad=1
    sed 's/`su2-build-1.log`, exit 0/`su2-build-1.log`, exit 1/' "$NOTE" > "$tmp/failed.md"
    expect "a yes beside a failed exit code fails" 1 "yes beside a failed exit code: Does SU2 with AD build here?" \
        bash "$0" check "$tmp/failed.md" "$EXTRACT" || bad=1
    expect "a missing extract fails" 1 "is not the extract's" bash "$0" check "$NOTE" "$tmp/absent.txt" || bad=1
    expect "the note passes" 0 "check: ok" bash "$0" check "$NOTE" "$EXTRACT" || bad=1
    rm -rf "$tmp"
    return "$bad"
}

case ${1:-} in
    fetch) fetch ;;
    a) part_a ;;
    b) part_b ;;
    c) part_c ;;
    check) check "${2:-$NOTE}" "${3:-$EXTRACT}" ;;
    selftest) selftest ;;
    cell) history_cell "$2" "$3" "$4" ;;
    pkg) not_installed "$2" ;;
    regime) regime "$2" ;;
    match) reference_match "$2" ;;
    pin) pin "$2" "$3" ;;
    stub) timed stub sleep 60 sleep "$2" ;;
    *) echo "usage: $0 fetch|a|b|c|check [note] [extract]|selftest|pkg <name>|regime <cfg>|match <log>|pin <name> <value>|cell <csv> <column> <first|last>|stub <seconds>" >&2; exit 2 ;;
esac
