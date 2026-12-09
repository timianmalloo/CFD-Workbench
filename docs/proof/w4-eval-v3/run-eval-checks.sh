#!/usr/bin/env bash
# run-eval-checks.sh - build the Core, Analysis and Cli test projects in Release and print every eval v3, replay and assistant line.
# Usage: bash docs/proof/w4-eval-v3/run-eval-checks.sh [log-dir]   (default: a new temporary directory)
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
logs="${1:-$(mktemp -d)}"
cd "$root"
status=0
for p in Core Analysis Cli; do
  dotnet build "tests/CfdWorkbench.$p.Tests/CfdWorkbench.$p.Tests.csproj" -c Release -nologo -v q > "$logs/$p.build.log" 2>&1
  if ! "tests/CfdWorkbench.$p.Tests/bin/Release/net10.0/CfdWorkbench.$p.Tests.exe" --harness > "$logs/$p.log" 2>&1; then status=1; fi
  grep -E '^(PASS|FAIL|SKIP) (EvalV3|AssistantEval|EvalGate|Cli_Assistant|AssistantSettingsStore)' "$logs/$p.log" || true
done
echo "logs: $logs"
exit $status
