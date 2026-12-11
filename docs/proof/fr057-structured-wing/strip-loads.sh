#!/usr/bin/env bash
# The span loading of a finished structured run (FR-063, FR-064): samples p, the wall shear and their face area vectors on the
# wing at the last time, then strip-loads.py sums them in span bands and checks the total against the solver's forceCoeffs.
# Usage (Git bash, repo root): strip-loads.sh <run-dir>      <run-dir> is run-structured-case.sh's output folder.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
run="$(cd "$1" && pwd)"
case_dir="$(ls -d "$run"/runs/runs/*/ | head -1)"
distro="${CFDW_DISTRO:-cfdw-openfoam2512-arm64}"
wsl_path() { local w; w="$(cygpath -w "$1")"; printf '/mnt/%s%s' "$(printf '%s' "${w:0:1}" | tr 'A-Z' 'a-z')" "$(printf '%s' "${w:2}" | tr '\\' '/')"; }
printf '%s\n' 'type surfaces;' 'libs (sampling);' 'writeControl writeTime;' 'surfaceFormat raw;' 'fields (p wallShearStress);' \
  'formatOptions { raw { normal yes; } }' \
  'surfaces { wing { type patch; patches (wing); interpolate false; triangulate false; } }' > "$case_dir/system/faceLoads"
MSYS_NO_PATHCONV=1 WSL_UTF8=1 wsl.exe -d "$distro" -u root --cd "$(wsl_path "$case_dir")" -e /usr/bin/openfoam2512 \
  postProcess -func faceLoads -latestTime -fields '(p wallShearStress)' > "$run/strip-loads.log" 2>&1
py -3.15 "$here/strip-loads.py" "$(cygpath -w "$case_dir")"
