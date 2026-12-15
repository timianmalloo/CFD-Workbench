#!/usr/bin/env bash
# FR-077: the 3D wing at the ends of the speed range, through the product pipeline (cfd-run run --mesher structured): the example wing
# at 25 knots, a tapered swept wing at 25 knots, the example at 8 knots and at 7 m/s, then the wider range's ends: both wings at
# 30 knots and the example at 6. About 1.5 h each on 16 ranks, 2 h at 30 knots; run
# nothing heavy beside them. Each run's record is <out>/<name>/run.json; y-plus.py reads its y+ by wall area. The cases stay under
# the output folder (git-ignored .tmp-cfd by default) and are never committed: they carry the host name.
# Usage (Git bash): bash docs/proof/fr077-speed-range/run-speeds.sh [out-dir] [name ...]     names: sp25 tap25 sp08 sp07 sp30 tap30 sp06
set -euo pipefail
cd "$(dirname "$0")/../../.."
out="${1:-.tmp-cfd/fr077}"; shift || true
names=("$@"); [ ${#names[@]} -gt 0 ] || names=(sp25 tap25 sp08 sp07 sp30 tap30 sp06)
mkdir -p "$out"; out="$(cd "$out" && pwd)"
dotnet build src/CfdWorkbench.Cli -c Release -v q -nologo
rm -rf "$out/cli"   # a copy, so a later build cannot touch the running solve
cp -r src/CfdWorkbench.Cli/bin/Release/net10.0 "$out/cli"
for name in "${names[@]}"; do
  case "$name" in
    sp25) speed=12.861111; foil=example ;;
    tap25) speed=12.861111; foil="$(cygpath -w "$PWD/docs/proof/fr077-speed-range/tapered.foil")" ;;
    sp08) speed=4.115556; foil=example ;;
    sp07) speed=7.0; foil=example ;;
    sp30) speed=15.433333; foil=example ;;
    tap30) speed=15.433333; foil="$(cygpath -w "$PWD/docs/proof/fr077-speed-range/tapered.foil")" ;;
    sp06) speed=3.086667; foil=example ;;
    *) echo "unknown run '$name'" >&2; exit 2 ;;
  esac
  mkdir -p "$out/$name/runs"
  "$out/cli/CfdWorkbench.Cli.exe" cfd-run run "$foil" --out "$(cygpath -w "$out/$name/case.cfdw.json")" --runs "$(cygpath -w "$out/$name/runs")" \
    --distro "${CFDW_DISTRO:-cfdw-openfoam2512-arm64}" --mesher structured --speed "$speed" --alpha 3 --json > "$out/$name/run.json"
  py -3.15 docs/proof/fr077-speed-range/y-plus.py "$out/$name"
done
