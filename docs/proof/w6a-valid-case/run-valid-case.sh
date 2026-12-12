#!/usr/bin/env bash
# W6a valid-case receipt (plan next-waves-windows-guided-openfoam, C row items 2, 4, 6).
# Runs the product pipeline through the CLI (`cfd-run run example`) in the qualified WSL2 distro and, beside it, an
# independent peak-RSS sampler inside the distro (max VmHWM of every process whose command line holds the runs root).
# Usage (Git bash or WSL bash on the Windows host, from the repo root):
#   bash docs/proof/w6a-valid-case/run-valid-case.sh [out-dir]
# Writes <out-dir>/run.json (the CLI's run record summary) and <out-dir>/vmhwm.txt (the sampler). Meshes and solver
# output stay under <out-dir>/runs (git-ignored .tmp-cfd by default) and are never committed: they carry the host name.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
out="${1:-$repo/.tmp-cfd/valid-case-$(date -u +%Y%m%dT%H%M%SZ)}"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
cli="$repo/src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe"
mkdir -p "$out/runs"
out="$(cd "$out" && pwd)"   # absolute: a relative <out-dir> broke the sampler path once the script cd'd into it (FR-074)
cd "$out"

win() { cygpath -w "$1"; }
wsl_path() { local w; w="$(win "$1")"; printf '/mnt/%s%s' "$(printf '%s' "${w:0:1}" | tr 'A-Z' 'a-z')" "$(printf '%s' "${w:2}" | tr '\\' '/')"; }

runs_wsl="$(wsl_path "$out/runs")"
sampler="$out/vmhwm-sampler.sh"
# The sampler is a file, then a run (no heredoc, no -c string with user data): it polls /proc every 0.5 s.
printf '%s\n' '#!/bin/bash' \
  'pattern="$1"; out="$2"; : > "$out"' \
  'while :; do' \
  '  for p in /proc/[0-9]*; do' \
  '    args=$(tr "\0" " " < "$p/cmdline" 2>/dev/null) || continue' \
  '    case "$args" in *"$pattern"*) ;; *) continue ;; esac' \
  '    case "$args" in *simpleFoam*|*snappyHexMesh*|*blockMesh*|*checkMesh*|*cartesianMesh*|*surfaceFeatureEdges*|*gmsh*|*gmshToFoam*) ;; *) continue ;; esac' \
  '    case "$args" in */usr/bin/time*|*openfoam2512*) continue ;; esac' \
  '    hwm=$(awk "/VmHWM/{print \$2}" "$p/status" 2>/dev/null) || continue' \
  '    [ -n "$hwm" ] && echo "${p#/proc/} $hwm $(echo "$args" | awk "{print \$1}")" >> "$out"' \
  '  done' \
  '  sleep 0.5' \
  'done' > "$sampler"

export WSL_UTF8=1 MSYS_NO_PATHCONV=1
wsl.exe -d "$distro" -u root --cd "$(wsl_path "$out")" -e /bin/bash "$(wsl_path "$sampler")" "$runs_wsl" "$(wsl_path "$out/vmhwm.txt")" &
sampler_pid=$!
trap 'kill "$sampler_pid" 2>/dev/null || true; wsl.exe -d "$distro" -u root -e /usr/bin/pkill -f -- vmhwm-sampler.sh || true' EXIT

"$cli" cfd-run --help >/dev/null 2>&1 || true
set +e
# CFDW_SECTION=root runs the 2D-section case of that station (Ruling 317) instead of the 3D wing.
if [ -n "${CFDW_SECTION:-}" ]; then case_args=(--section "$CFDW_SECTION"); else case_args=(--mesher "${CFDW_MESHER:-gmsh}"); fi
# CFDW_STUDY: grid-study options of the structured mesh, e.g. "--core-cells 24" (FR-063, FR-064).
read -r -a study_args <<< "${CFDW_STUDY:-}"
case_args+=("${study_args[@]}")
"$cli" cfd-run run example --out "$(win "$out/valid-case.cfdw.json")" --runs "$(win "$out/runs")" --distro "$distro" "${case_args[@]}" --json > "$out/run.json"
status=$?
set -e
echo "cli exit=$status out=$out"
# Independent peak: the largest VmHWM (KiB) per application seen by the sampler.
awk '{ if ($2 > max[$3]) max[$3] = $2 } END { for (a in max) printf "VMHWM_MAX %s %d KiB\n", a, max[a] }' "$out/vmhwm.txt" | sort
exit "$status"
