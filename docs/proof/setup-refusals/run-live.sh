#!/usr/bin/env bash
# Live start for Ruling 344 item 3: does a runs folder with an accented letter (non-ASCII) run, or must it be refused?
# One run through the product pipeline (cfd-run run: CfdCasePipelineService + LocalCfdRunSubstrate, the substrate every product
# surface uses): the root 2D-section case, 20 SIMPLE iterations, under a runs folder named "Zoë" (U+00EB, two bytes in UTF-8).
# Pass rule, written before the run (README): the case stages under the named folder, blockMesh, checkMesh and simpleFoam each
# start there (their logs are in the case folder, none says fileName::stripInvalid), checkMesh prints its summary and simpleFoam
# iterates. Pass: such names stay admitted (RunSetupRefusals.RefusesNonAscii = false). Fail: they join the refused set.
# Needs: Windows, the qualified WSL 2 distro, and the solver lease in a window the coordinator grants (never beside a solve).
# Output stays under .tmp-cfd/ (git-ignored; logs carry the host and user names). Usage: bash docs/proof/setup-refusals/run-live.sh
set -euo pipefail
cd "$(dirname "$0")/../../.."
mkdir -p .tmp-cfd

lease_dir=${CFDW_LEASE_DIR:-D:/Projects/CFD-Workbench/.tmp-cfd}
busy="$lease_dir/SOLVER-BUSY"
hold="$lease_dir/JOIN-HOLD"
if [ -e "$busy" ] || [ -e "$hold" ]; then
  echo "the machine is leased: $(cat "$busy" "$hold" 2>/dev/null)" >&2
  exit 2
fi
owner="t8-setup-refusals $(date -u +%FT%TZ) non-ascii runs folder (2D section, 20 iterations)"
echo "$owner" > "$busy"
# Release only our own line: a lease another owner wrote since is left alone.
trap 'if [ "$(cat "$busy" 2>/dev/null)" = "$owner" ]; then rm -f "$busy"; fi' EXIT

cli=src/CfdWorkbench.Cli/bin/Release/net10.0/CfdWorkbench.Cli.exe
dotnet build src/CfdWorkbench.Cli/CfdWorkbench.Cli.csproj -c Release -v q -nologo
base=".tmp-cfd/non-ascii proof $(date -u +%Y%m%dT%H%M%SZ)"
runs="$base/Zoë/cfd-runs"
mkdir -p "$runs"
status=0

started=$SECONDS
set +e
"$cli" cfd-run run example --section root --max-iterations 20 --out "$base/run.cfdw.json" --runs "$(cd "$runs" && (pwd -W 2>/dev/null || pwd))" \
  > "$base/cli.log" 2>&1
cli_exit=$?
set -e
echo "== cli exit $cli_exit after $((SECONDS - started)) s (log: $base/cli.log)"
case_dir=$(find "$runs" -mindepth 2 -maxdepth 2 -type d -path "*/runs/*" | head -n 1)
if [ -z "$case_dir" ]; then echo "FAIL: no case folder staged under the named folder"; exit 1; fi
echo "case folder: $case_dir"
for app in blockMesh checkMesh simpleFoam; do
  log="$case_dir/log.$app"
  if [ ! -f "$log" ]; then echo "FAIL $app: no log in the case folder"; status=1; continue; fi
  if grep -q "stripInvalid" "$log"; then echo "FAIL $app: fileName::stripInvalid"; status=1; continue; fi
  echo "PASS $app: started under the non-ASCII folder"
done
if grep -q "Mesh OK\|Failed [0-9]* mesh checks" "$case_dir/log.checkMesh" 2>/dev/null; then echo "PASS checkMesh: ran its checks"; else echo "FAIL checkMesh: no check summary"; status=1; fi
if grep -q "^Time = " "$case_dir/log.simpleFoam" 2>/dev/null; then echo "PASS simpleFoam: iterated (last $(grep "^Time = " "$case_dir/log.simpleFoam" | tail -n 1))"; else echo "FAIL simpleFoam: no iteration"; status=1; fi
grep -o '"state":"[A-Za-z]*"' "$base/cli.log" | head -n 1 || true
exit $status
