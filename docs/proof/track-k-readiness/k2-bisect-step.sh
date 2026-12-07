#!/usr/bin/env bash
# Track K2 bisect step for Analysis_FourViews_...: good when the 1500-wide window's conditions band is 1234 px wide
# (docs/proof/dx/red-first.md:133), bad when it is narrower. 125 (skip) when the commit does not build or prints no line.
set -uo pipefail
out=${K2_OUT:?set K2_OUT to a log folder outside .tmp-tests (the gate clears .tmp-tests)}
tree=$(pwd)
sha=$(git rev-parse --short HEAD)
log="$out/bisect-$sha.log"
if ! dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q -nologo > "$log.build" 2>&1; then
  echo "$sha build-failed" >> "$out/bisect.txt"; exit 125
fi
exe="$tree/tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe"
CFD_TEST_ONLY=Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870 timeout 300 "$exe" --harness --readiness > "$log" 2>&1
if ! grep -q "MEASURE find-alpha 1500" "$log"; then
  CFD_TEST_ONLY=Analysis_FourViews_At1280x800_AndGeometryUnchangedAt1500x870 timeout 300 "$exe" --harness > "$log" 2>&1
fi
line=$(grep "MEASURE find-alpha 1500" "$log" | head -1)
[ -z "$line" ] && { echo "$sha no-line" >> "$out/bisect.txt"; exit 125; }
band=$(echo "$line" | sed -E 's/.*, band ([0-9.]+),.*/\1/')
echo "$sha band=$band" >> "$out/bisect.txt"
[ "$band" = "1234" ] && exit 0
exit 1
