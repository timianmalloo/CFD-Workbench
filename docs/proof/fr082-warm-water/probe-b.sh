#!/usr/bin/env bash
# FR-082 option B's mesh-only probe (design-thinner-cell.md, "Option B as coded" and "The pole fix"). Run from the repository root of
# the tree, inside a machine window the coordinator gives, holding the lease it names. Builds and meshes only: no solver.
#   1. red at 1.4 um: B and the pole fix ungated (no Math.Max, no Math.Min, no early return in PoleFanLeArc). Both derived-settings
#      pins must FAIL; the file is then restored.
#   2. green: both derived-settings pins and the 8 node-pinned meshes (every StructuredWingMesh check; the survey skips without its
#      variable), so 1.4 and 1.25 um are unchanged.
#   3. the survey: example and tapered at 1.25 and 1.15 um, with the pole fan (arc, pole angle, lines into the pole, first seam gap,
#      LE arc) and each worst cell's position and extents.
# Logs: .tmp-cfd/probe-b-*.log. Exit status: 0 only if step 1 was red and step 2 was green (the survey is read, not gated).
set -u -o pipefail
mesh=src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs
exe=tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.exe
# Both builds are --no-incremental and every restore is touched: a file restored with an old time left MSBuild reusing the other
# build's binary (W2-R2's lesson), so the green run could test the red code.
build() { dotnet build tests/CfdWorkbench.Core.Tests/CfdWorkbench.Core.Tests.csproj -c Release --no-incremental -v q -nologo > ".tmp-cfd/probe-b-build-$1.log" 2>&1; }
mkdir -p .tmp-cfd
git diff --quiet -- "$mesh" || { echo "probe-b: $mesh has uncommitted changes; commit them first"; exit 2; }

cp "$mesh" .tmp-cfd/probe-b-mesh.bak
sed -i 's|Math.Max(h1, 2.0 \* ThinFirstLayerHeightMeters / o.Refinement)|2.0 * ThinFirstLayerHeightMeters / o.Refinement|; s|Math.Min(1, firstLayerHeightMeters / ThinFirstLayerHeightMeters)|firstLayerHeightMeters / ThinFirstLayerHeightMeters|; /if (firstLayerHeightMeters >= ThinFirstLayerHeightMeters) return leArc;/d' "$mesh"
if [ "$(git diff --numstat -- "$mesh" | cut -f2)" != 3 ]; then echo "probe-b: the red fault did not change exactly 3 lines"; cp .tmp-cfd/probe-b-mesh.bak "$mesh" && touch "$mesh"; exit 2; fi
build red || { echo "probe-b: red build failed"; cp .tmp-cfd/probe-b-mesh.bak "$mesh" && touch "$mesh"; exit 2; }
CFD_TEST_ONLY=StructuredWingMesh_DerivedSettings "$exe" --harness > .tmp-cfd/probe-b-red.log 2>&1
cp .tmp-cfd/probe-b-mesh.bak "$mesh" && touch "$mesh"
git diff --quiet -- "$mesh" || { echo "probe-b: restore failed"; exit 2; }
fails=$(grep -c "^FAIL StructuredWingMesh_DerivedSettings" .tmp-cfd/probe-b-red.log)
[ "$fails" = 2 ] && red=1 || red=0
echo "step 1 (red at 1.4 um): $fails of 2 pins failed, $([ $red = 1 ] && echo seen red || echo NOT red)"

build green || { echo "probe-b: green build failed"; exit 2; }
CFD_TEST_ONLY=StructuredWingMesh "$exe" --harness > .tmp-cfd/probe-b-green.log 2>&1
green=$?
echo "step 2 (pins): exit $green; $(grep -c '^PASS' .tmp-cfd/probe-b-green.log) PASS, $(grep -c '^FAIL' .tmp-cfd/probe-b-green.log) FAIL"

CFDW_MESH_SURVEY=1.25,1.15 CFDW_MESH_SURVEY_WINGS=example,tapered CFD_TEST_ONLY=StructuredWingMesh_Survey "$exe" --harness > .tmp-cfd/probe-b-pole.log 2>&1
grep -h "^SURVEY " .tmp-cfd/probe-b-pole.log
grep -ho "^SURVEY-DETAIL [a-z]* | cell [0-9.]* um\|pole fan: [^|]*" .tmp-cfd/probe-b-pole.log
[ $red = 1 ] && [ $green = 0 ]
