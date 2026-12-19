#!/usr/bin/env bash
# Reproduce the FR-137 150 % DPI proof: build Release once, then run the four Desktop suites and the settle-wait scan.
# Run from the repository root, in Git bash, on a machine whose primary display is at 150 % (RenderScaling 1.5).
set -uo pipefail
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
dotnet build tests/CfdWorkbench.Desktop.Tests/CfdWorkbench.Desktop.Tests.csproj -c Release -v q --nologo || exit 1
status=0
for suite in section-editor views properties-cells readiness; do
  env -u CFD_TEST_ONLY "$exe" --harness "--$suite" > ".tmp-tests/fr137-$suite.log" 2>&1 || status=1
  grep -E "^(SCALE_CONTEXT|FAIL|MEASURE (SaveDialog|DC-3|baselines|area-geometry))|view-gutter" ".tmp-tests/fr137-$suite.log"
done
CFD_TEST_ONLY=SettleWait_SourceScan "$exe" --harness --controller-shell || status=1
exit $status
