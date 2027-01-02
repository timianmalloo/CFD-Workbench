#!/usr/bin/env bash
# Off-product smoke and undo. Usage: bash smoke.sh /absolute/workdir
set -Eeuo pipefail
export LC_ALL=C TZ=UTC
SU2_COMMIT=12eb826f049ef7f67df974dfcb44cf36ee07c0f8
CASES_COMMIT=790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f
CFG_SHA=32082811641ce65ef7d359061c84d24de915810f516e258fc657535481953a44
MESH_SHA=9094b51c2628d3bb4c865d774b2308dbb59a213ad19c007cfcd7d57e7aaeebeb
PREFIX=opt/cfdw/su2-8.5.0
REFERENCE=0.307738
TOLERANCE=0.01
scratch= pid=

fail() { printf 'FAIL: %s\n' "$*" >&2; return 1; }
trap 'rc=$?; printf "FAIL: smoke (exit %s) at line %s: %s\n" "$rc" "$LINENO" "$BASH_COMMAND" >&2; exit "$rc"' ERR
cleanup() {
  local rc=$? cleanup_rc=0
  if [[ -n $pid ]]; then
    if kill -0 "$pid" 2>/dev/null; then
      kill -TERM -- "-$pid" 2>/dev/null || cleanup_rc=$?
      wait "$pid" 2>/dev/null || :
    fi
  fi
  if [[ -n $scratch && -d $scratch && $scratch == "$work"/.smoke.* ]]; then
    if rm -rf -- "$scratch"; then printf 'UNDO: removed only %s\n' "$scratch"; else cleanup_rc=$?; fi
  fi
  if (( cleanup_rc != 0 )); then printf 'FAIL: undo (exit %s)\n' "$cleanup_rc" >&2; if (( rc == 0 )); then rc=$cleanup_rc; fi; fi
  trap - EXIT
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
step() {
  local label=$1 rc; shift
  printf 'STEP: %s\n' "$label"
  if "$@"; then return 0; else rc=$?; printf 'FAIL: %s (exit %s)\n' "$label" "$rc" >&2; return "$rc"; fi
}
json_string() { python3 -c 'import json,sys; print(json.dumps(sys.argv[1]))' "$1"; }
field() { python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))[sys.argv[2]])' "$1" "$2"; }
sha() { sha256sum "$1" | awk '{print $1}'; }

if (( $# != 1 )) || [[ $1 != /* ]]; then fail 'usage: bash smoke.sh /absolute/workdir'; exit 2; fi
work=$1
if (( EUID == 0 )); then fail 'smoke must run as an unprivileged user (UID 0 refused; never use MPI root overrides)'; exit 2; fi
if [[ ! -d $work || -L $work ]]; then fail "missing or linked workdir: $work"; exit 2; fi
if [[ -e $work/smoke.json || -L $work/smoke.json ]]; then fail "refusing existing $work/smoke.json"; exit 2; fi
processor=$(uname -m)
case $processor in x86_64|aarch64) ;; *) fail "unsupported processor: $processor"; exit 2 ;; esac
archive=su2-8.5.0-$processor.tar.gz

check_inputs() {
  local got
  got=$(field "$work/build.json" processor) || return $?
  if [[ $got != "$processor" ]]; then fail "archive processor $got differs from $processor"; return 1; fi
  got=$(field "$work/build.json" archive) || return $?
  if [[ $got != "$archive" ]]; then fail "unexpected archive $got"; return 1; fi
  got=$(field "$work/build.json" su2_commit) || return $?
  if [[ $got != "$SU2_COMMIT" ]] || [[ $(git -C "$work/source" rev-parse HEAD) != "$SU2_COMMIT" ]]; then fail 'SU2 source pin differs'; return 1; fi
  got=$(field "$work/build.json" testcases_commit) || return $?
  if [[ $got != "$CASES_COMMIT" ]] || [[ $(git -C "$work/testcases" rev-parse HEAD) != "$CASES_COMMIT" ]]; then fail 'TestCases pin differs'; return 1; fi
  got=$(field "$work/build.json" archive_sha256) || return $?
  if [[ ! $got =~ ^[0-9a-f]{64}$ ]] || [[ $(sha "$work/$archive") != "$got" ]]; then fail 'archive SHA-256 differs'; return 1; fi
  got=$(field "$work/build.json" su2_cfd_sha256) || return $?
  if [[ ! $got =~ ^[0-9a-f]{64}$ ]]; then fail 'missing SU2_CFD SHA-256'; return 1; fi
  if [[ $(sha "$work/source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg") != "$CFG_SHA" ]]; then fail 'case config SHA-256 differs'; return 1; fi
  if [[ $(sha "$work/testcases/euler/naca0012/mesh_NACA0012_inv.su2") != "$MESH_SHA" ]]; then fail 'case mesh SHA-256 differs'; return 1; fi
  cp "$work/$archive" "$scratch/archive.tar.gz" || return $?
  if [[ $(sha "$scratch/archive.tar.gz") != "$(field "$work/build.json" archive_sha256)" ]]; then fail 'copied archive SHA-256 differs'; return 1; fi
  printf 'CASE: SU2 euler/naca0012 inv_NACA0012_Roe.cfg; mesh from pinned TestCases\n'
  printf 'INPUT SHA-256: config=%s mesh=%s\n' "$CFG_SHA" "$MESH_SHA"
}
install() {
  local rc
  python3 -c 'import pathlib,sys,tarfile; p=pathlib.PurePosixPath; a=tarfile.open(sys.argv[1]); m=a.getmembers(); names=[x.name for x in m]; root=("opt","cfdw","su2-8.5.0"); valid=lambda n: n in (".","./") or (bool(n) and not n.startswith("/") and ".." not in p(n).parts and (p(n).parts[:3] == root or root[:len(p(n).parts)] == p(n).parts)); assert len(names)==len(set(names)) and all(valid(x.name) and (x.isdir() or x.isreg()) for x in m), "unsafe archive: duplicate, link or escaping path"; assert any(x.name in ("./opt/cfdw/su2-8.5.0/bin/SU2_CFD","opt/cfdw/su2-8.5.0/bin/SU2_CFD") and x.isreg() for x in m), "SU2_CFD missing"' "$scratch/archive.tar.gz" || return $?
  mkdir -p "$scratch/install" "$scratch/home" "$scratch/case" || return $?
  chmod 700 "$scratch/install" "$scratch/home" "$scratch/case" || return $?
  tar -xzf "$scratch/archive.tar.gz" -C "$scratch/install" --no-same-owner || return $?
  local binary=$scratch/install/$PREFIX/bin/SU2_CFD
  if [[ -L $binary || ! -x $binary ]]; then fail 'extracted SU2_CFD is linked or not executable'; return 1; fi
  if [[ $(sha "$binary") != "$(field "$work/build.json" su2_cfd_sha256)" ]]; then fail 'extracted SU2_CFD SHA-256 differs'; return 1; fi
  if [[ -L $scratch/case || -L $scratch/home ]]; then fail 'owned case/HOME is linked'; return 1; fi
  cp "$work/source/TestCases/euler/naca0012/inv_NACA0012_Roe.cfg" "$scratch/case/original.cfg" || return $?
  cp "$work/testcases/euler/naca0012/mesh_NACA0012_inv.su2" "$scratch/case/mesh_NACA0012_inv.su2" || return $?
  if [[ $(sha "$scratch/case/original.cfg") != "$CFG_SHA" || $(sha "$scratch/case/mesh_NACA0012_inv.su2") != "$MESH_SHA" ]]; then fail 'copied case SHA-256 differs'; return 1; fi
  sed -E '/^[[:space:]]*(ITER|WRT_PERFORMANCE|HISTORY_OUTPUT)[[:space:]]*=/d' "$scratch/case/original.cfg" > "$scratch/case/smoke.cfg" || return $?
  printf '\nITER= 21\nWRT_PERFORMANCE= YES\nHISTORY_OUTPUT= (INNER_ITER, LIFT)\n' >> "$scratch/case/smoke.cfg" || return $?
}
solve() {
  local opts=() rc=0
  if (( $(nproc) < 8 )); then opts+=(--oversubscribe); fi
  printf 'RANKS: 8; --oversubscribe: %s; UID: %s; fresh HOME outside case\n' "${opts[*]:-not needed}" "$EUID"
  (cd "$scratch/case" && exec setsid /usr/bin/env -i HOME="$scratch/home" USER="$(id -un)" LOGNAME="$(id -un)" PATH=/usr/bin:/bin LC_ALL=C TZ=UTC OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 MKL_NUM_THREADS=1 /usr/bin/mpirun -n 8 "${opts[@]}" "$scratch/install/$PREFIX/bin/SU2_CFD" "$scratch/case/smoke.cfg") > "$scratch/solver.log" 2>&1 &
  pid=$!
  if wait "$pid"; then rc=0; else rc=$?; fi
  pid=
  if (( rc != 0 )); then cat "$scratch/solver.log"; fail "mpirun exit $rc"; return "$rc"; fi
  tail -25 "$scratch/solver.log" || return $?
  awk '
    /Performance Summary/ { perf++ }
    /Cores:/ { if ($0 ~ /Cores:[[:space:]]*8[[:space:]]*\|/) cores++ }
    /Exit Success \(SU2_CFD\)/ { exits++ }
    END { printf "PERFORMANCE: summaries=%d cores8=%d exits=%d\n", perf, cores, exits; if (perf!=1 || cores!=1 || exits!=1) exit 1 }
  ' "$scratch/solver.log" || return $?
  if [[ $(sha "$scratch/install/$PREFIX/bin/SU2_CFD") != "$(field "$work/build.json" su2_cfd_sha256)" ]]; then fail 'SU2_CFD hash changed during run'; return 1; fi
}
history() {
  awk -F, '
    function trim(x) { gsub(/["\r ]/, "", x); return x }
    NR==1 { for (i=1;i<=NF;i++) { h=trim($i); if (h=="Inner_Iter") it=i; if (h=="CL") cl=i } if (!it || !cl) { bad=2; exit } next }
    { v=trim($it); f=trim($cl); if (v !~ /^[0-9]+$/ || v+0!=rows || f !~ /^[+-]?([0-9]+([.][0-9]*)?|[.][0-9]+)([eE][+-]?[0-9]+)?$/) { bad=3; exit } rows++; last=f }
    END { if (bad) exit bad; if (rows!=21) exit 4; print last }
  ' "$scratch/case/history.csv"
}
record() {
  local lift reference_match binary_hash archive_hash rc
  if lift=$(history); then :; else rc=$?; fail 'history must have contiguous Inner_Iter 0..20 and finite CL, including the last row'; return "$rc"; fi
  reference_match=$(awk -v x="$lift" -v ref="$REFERENCE" -v tol="$TOLERANCE" 'BEGIN { d=x-ref; if(d<0)d=-d; print (d<=tol ? "true" : "false") }') || return $?
  binary_hash=$(field "$work/build.json" su2_cfd_sha256) || return $?
  archive_hash=$(field "$work/build.json" archive_sha256) || return $?
  printf '{\n  "processor":%s,\n  "uid":%s,\n  "ranks":8,\n  "performance_summaries":1,\n  "cores":8,\n  "exit_success":1,\n  "history_rows":21,\n  "last_inner_iter":20,\n  "scalar":"CL",\n  "lift":%s,\n  "reference":{"source":"SU2 parallel_regression.py naca0012, two ranks","ranks":2,"lift":%s,"absolute_tolerance":%s,"matches":%s},\n  "config_sha256":%s,\n  "mesh_sha256":%s,\n  "archive_sha256":%s,\n  "su2_cfd_sha256":%s,\n  "seconds":%s\n}\n' \
    "$(json_string "$processor")" "$EUID" "$lift" "$REFERENCE" "$TOLERANCE" "$reference_match" \
    "$(json_string "$CFG_SHA")" "$(json_string "$MESH_SHA")" "$(json_string "$archive_hash")" "$(json_string "$binary_hash")" "$SECONDS" > "$scratch/smoke.json.part" || return $?
  ln "$scratch/smoke.json.part" "$work/smoke.json" || return $?
  printf 'LIFT last row: %s; upstream two-rank reference: %s; tolerance: %s; match: %s\n' "$lift" "$REFERENCE" "$TOLERANCE" "$reference_match"
  if [[ $reference_match != true ]]; then fail "last-row CL $lift differs from upstream reference $REFERENCE by more than $TOLERANCE"; return 1; fi
}

scratch=$(mktemp -d "$work/.smoke.XXXXXX")
chmod 700 "$scratch"
step 'check pins and archive; copy inputs' check_inputs
step 'validate archive paths and types; extract and hash SU2_CFD' install
step 'run 8 ranks as one unprivileged solver' solve
step 'validate complete history and independent upstream reference' record
cat "$work/smoke.json"
