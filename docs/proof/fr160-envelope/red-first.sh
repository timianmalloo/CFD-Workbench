#!/usr/bin/env bash
# FR-160 red first: the new tests against the base code (src/ stashed), then the code restored. Expect a compile red: the base has no
# three-argument FirstLayerHeightFor, no HeldH1, no FinestFirstLayerHeightMeters and no ModelledP95.
set -uo pipefail
cd "$(dirname "$0")/../../.."
git stash push --quiet -- src/
dotnet build tests/CfdWorkbench.Core.Tests -c Release -v q -nologo > .tmp-cfd/red-core.log 2>&1
core=$?
dotnet build tests/CfdWorkbench.Analysis.Tests -c Release -v q -nologo > .tmp-cfd/red-analysis.log 2>&1
analysis=$?
git stash pop --quiet
echo "red: core build exit $core, analysis build exit $analysis"
grep -ohE 'error CS[0-9]+: [^[]+' .tmp-cfd/red-core.log .tmp-cfd/red-analysis.log | sort | uniq -c
