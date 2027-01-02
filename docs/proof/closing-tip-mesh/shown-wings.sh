#!/usr/bin/env bash
# The three shown wings at the product's four first cells, and two wakes: the mesher's own checks, and the layers and the lean as the product reads them.
# No checkMesh and no solve. About 45 s and 3 to 6 GB a mesh; each mesh is removed after it was read. Output of 2 January 2027: shown-wings.txt.
# (The peak of memory in that file was read by a wrapper that is not kept.)
# Usage (repo root): bash docs/proof/closing-tip-mesh/shown-wings.sh <scratch folder> <swept tip-chord-10 .foil> [wing:first cell:wake angle ...]
set -uo pipefail
out="${1:?scratch folder}"; swept="${2:?the edited Swept, docs/proof/foil-classes/trials}"; shift 2
here=docs/proof/closing-tip-mesh; wings=tests/CfdWorkbench.Core.Tests/WingFamily
[ $# -gt 0 ] || set -- {ellipse,gull5,swept10}:{1.40,1.25,1.15,1.00}:3 ellipse:1.40:{-4,10} gull5:1.15:{-4,10}
for job in "$@"; do
  IFS=: read -r wing cell angle <<< "$job"
  case "$wing" in ellipse) foil=$wings/closing-sheared-ellipse.foil;; gull5) foil=$wings/closing-sheared-ellipse-gull5.foil;; swept10) foil="$swept";; *) echo "unknown wing $wing"; exit 2;; esac
  case="$out/$wing-$cell-$angle"; mkdir -p "$case"
  dotnet run -c Release --project $here/mesher -- "$foil" --cell "$cell" --angle "$angle" --volume --write "$case" > "$case/mesher.txt" 2>&1
  echo "## $wing cell $cell angle $angle: exit $? $(tail -1 "$case/mesher.txt")"
  grep -h "^FAIL\|SURFACE-DISTANCE\|MESH-ANGLE\|MESH-ASPECT\|LAYER-GROWTH\|^volume" "$case/mesher.txt" | cut -c1-130
  dotnet run -c Release $here/first-solve/product-reads.cs -- "$case" --mesh-only | grep "growth\|outer tilt"
  rm -rf "$case/constant"
done
