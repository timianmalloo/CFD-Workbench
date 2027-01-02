#!/usr/bin/env bash
# plant.sh <scratch folder> <tip|nose-pole|trailing-edge|bend|bend-plain>: one fault in a COPY of the mesher, and what the family says of it.
# Twice: the wings of that regime are meshed by the copy and compared with table.tsv; and the compact set of the normal tests runs on the copy, where
# the witness must fail with its name, the measure and the change. Exit 0: both found the fault. HEAVY as in run.sh.
set -u
scratch=${1:?scratch folder}; regime=${2:?regime}
cd "$(dirname "$0")/../../.." || exit 2
. tools/py-resolve.sh
case $regime in
  # The outline of a turned tip is held almost straight, so the corner is squared off further.
  tip) from='blend \* 0\.14;'; to='blend * 0.02;'; wings=radius10,closing-sheared-ellipse; must='deviation_mm|box'; witness=radius10; says='deviation_mm [0-9.]+ -> [0-9.]+';;
  # The last lines of the teardrop come into the pole on a narrower arc.
  nose-pole) from='leArc = r \* 16\.0'; to='leArc = r * 11.0'; wings=base,recipe-Tapered; must='skewness|nonorth_deg'; witness=base; says='skewness [0-9.]+ -> [0-9.]+';;
  # The first piece of the teardrop beside the sharp edge is three times as long.
  trailing-edge) from='teArc = 0\.1 \* r'; to='teArc = 0.3 * r'; wings=base,thickness7; must='nonorth_deg|weight|aspect'; witness=base; says=' weight [0-9.]+ -> [0-9.]+';;
  # The outer sections of a bent tip may leave the drawn height by 2.1 mm in place of 0.21.
  # The surface distance does not see it: the squared nose is already farther than 2.1 mm, and that one largest value hides the rest.
  bend) from='rawMeanZ - 0\.00021, rawMeanZ \+ 0\.00021'; to='rawMeanZ - 0.0021, rawMeanZ + 0.0021'; wings=closing-sheared-ellipse-gull5,hard-r37; must='box|margin'; witness=hard-r37; says='box_dev_mm [0-9.]+ -> [0-9.]+';;
  # Each section is taken 0.2 % of the half span inboard of its station: on a bent tip that is a wrong height, and the tip itself is plain.
  bend-plain) from='PlacedSections\(source, \[\.\. wingY\.Select\(v => Math\.Clamp\(v \/ halfSpan, 0, 1\)\)\], xs'; to='PlacedSections(source, [.. wingY.Select(v => Math.Clamp(0.998 * v \/ halfSpan, 0, 1))], xs'; wings=winglet45,winglet-45; must='surface_mm'; witness=winglet-45; says='surface_mm [0-9.]+ -> [0-9.]+';;
  *) echo "no such regime: $regime"; exit 2;;
esac
copy="$scratch/$regime"; rm -rf "$copy"; mkdir -p "$copy"
git ls-files -z -- src tests docs/proof/wing-family docs/examples tools '*.props' '*.slnx' '*.json' | tar --null -T - -cf - 2> /dev/null | tar -xf - -C "$copy" || exit 2
mesher="$copy/src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs"
sed -i -E "s/$from/$to/" "$mesher"
[ "$(diff src/CfdWorkbench.Core/CfdRun/StructuredWingMesh.cs "$mesher" | grep -c '^>')" = 1 ] || { echo "$regime: the fault is not planted in one line"; exit 2; }
bash "$copy/docs/proof/wing-family/run.sh" "$copy/planted.tsv" "$wings" 1.40 || exit 2
awk -F'\t' 'NR==FNR{want[$2" "$3]=1; next} FNR==1 || ($2" "$3 in want)' "$copy/planted.tsv" docs/proof/wing-family/table.tsv > "$copy/before.tsv"
py docs/proof/wing-family/table.py compare "$copy/before.tsv" "$copy/planted.tsv" > "$copy/compare.txt"; worse=$?
cat "$copy/compare.txt"
[ $worse = 1 ] && sed -n '/^WORSE/{s/; better: .*//;p}' "$copy/compare.txt" | grep -qE "$must" || { echo "$regime: NOT found by the comparison"; exit 1; }
( cd "$copy" && ${HEAVY:-} dotnet build tests/CfdWorkbench.Core.Tests -c Release -nologo -v q -nodeReuse:false ) > "$copy/build.log" 2>&1 || { tail "$copy/build.log"; exit 2; }
( cd "$copy" && ${HEAVY:-} dotnet tests/CfdWorkbench.Core.Tests/bin/Release/net10.0/CfdWorkbench.Core.Tests.dll -method '*Family_CompactSet*' ) > "$copy/compact.log" 2>&1; red=$?
grep -E ' is not as in table.tsv: ' "$copy/compact.log"
[ $red != 0 ] && grep -E "^ *$witness at 1.40 um is not as in table.tsv: " "$copy/compact.log" | grep -qE "$says" && { echo "$regime: found, by the comparison and by $witness in the compact set"; exit 0; }
echo "$regime: NOT found by the compact set"; exit 1
