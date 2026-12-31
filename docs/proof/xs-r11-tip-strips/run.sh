#!/usr/bin/env bash
# Runs every case of README section 1 that is not there yet, each in its own slot; from the repo root.
#   bash docs/proof/xs-r11-tip-strips/run.sh <slot script> <folder with the .foil files and bin/>
set -u
slot="$1"; here="$2"
one() { # <output> <probe arguments...>
  local out="$here/$1"; shift
  [ -s "$out" ] && return 0
  bash "$slot" xs-r11 "$here/bin/probe.exe" "$@" > "$out.part" || { echo "failed: $*"; return 1; }
  grep -v "^heavy:" "$out.part" > "$out" && rm "$out.part" && echo "$out"
}
one controls.tsv controls "$here/R.foil" || exit 1
for n in 64 32 128 256; do
  for w in C B R C3; do one "$w-$n.tsv" wing "$w" "$here/$w.foil" "$n" || exit 1; done
  one "ellipse-$n.tsv" ellipse "$here/C.foil" "$n" || exit 1
done
for w in C B R C3; do one "$w-cut.tsv" cut "$w" "$here/$w.foil" 64 || exit 1; done
echo complete
