#!/usr/bin/env bash
# FR-160 Step 3: OpenFOAM checkMesh on the example and tapered wings at 1.00 um, mesh only, no solve.
# The Core harness's probe writes each mesh as a case under .tmp-cfd/fr160-cases (out of git); checkMesh runs in the WSL distro.
# Usage (Git bash, repo root): bash docs/proof/fr160-envelope/checkmesh.sh [distro] [--reuse]   (--reuse: keep the written cases)
set -uo pipefail
cd "$(dirname "$0")/../../.."
distro="${1:-cfdw-openfoam2512-arm64}"
out=.tmp-cfd/fr160-cases
if [ "${2:-}" != "--reuse" ]; then
  rm -rf "$out"
  mkdir -p "$out"
  # The case writer is probe-only (checkmesh-writer.patch): applied for this build, reverted right after the probe.
  patch=docs/proof/fr160-envelope/checkmesh-writer.patch
  git apply "$patch" || exit 1
  dotnet build tests/CfdWorkbench.Core.Tests -c Release -v q -nologo > .tmp-cfd/fr160-writer-build.log 2>&1
  CFDW_MESH_SURVEY=1.0 CFDW_MESH_SURVEY_WINGS=example,tapered CFDW_MESH_SURVEY_WRITE="$out" CFD_TEST_ONLY=StructuredWingMesh_Survey \
    tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe --harness > .tmp-cfd/fr160-probe.log 2>&1
  git apply -R "$patch"
fi
grep -E '^SURVEY |^SURVEY-COUNT' .tmp-cfd/fr160-probe.log
win="$(pwd -W)/$out"
lin="$(wsl.exe -d "$distro" -- wslpath -a "$win" | tr -d '\r')"
header='FoamFile { version 2.0; format ascii; class dictionary; object'
for case in "$out"/*/; do
  name="$(basename "$case")"
  # checkMesh reads fvSchemes and fvSolution; it uses none of their entries.
  printf '%s fvSchemes; }\nddtSchemes { default steadyState; } gradSchemes { default Gauss linear; } divSchemes { default none; }\nlaplacianSchemes { default Gauss linear corrected; } interpolationSchemes { default linear; } snGradSchemes { default corrected; }\n' "$header" > "$case/system/fvSchemes"
  printf '%s fvSolution; }\nsolvers { }\n' "$header" > "$case/system/fvSolution"
  wsl.exe -d "$distro" -- bash -c "source /usr/lib/openfoam/openfoam2512/etc/bashrc && checkMesh -case '$lin/$name' -noFunctionObjects" \
    > "$out/checkMesh-$name.log" 2>&1
  status=$?
  echo "== $name (checkMesh exit $status)"
  grep -E '^ +cells:|Max aspect ratio|non-orthogonality Max|Max skewness|Failed [0-9]+ mesh checks|Mesh OK|negative|Zero or negative|FATAL' "$out/checkMesh-$name.log"
done
