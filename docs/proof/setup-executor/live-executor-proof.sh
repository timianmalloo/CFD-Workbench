#!/usr/bin/env bash
# live-executor-proof.sh [scratch-name] [identify-distro] - reproduces the Ruling 340 live proof of the setup executor on this computer.
# Runs the opt-in check SetupExecutor_Live_ScratchName_RunQualifyRemove: the setup executor (the code the window's button and
# `solver-setup run` drive) downloads the pinned Ubuntu image for this processor, imports it under the scratch name, adds the
# signed package source, installs the pinned OpenFOAM, identifies and smokes it; the product's own check then qualifies the scratch
# distro, and the executor's Remove takes it away. The app root is under .tmp-cfd and holds a space, as the product's does.
# With identify-distro (Ruling 346 D4), SetupExecutor_Live_PackageCheck_ReadOnly also reads that distro's OpenFOAM packages
# against the pins with three read-only root commands; the real setup actions refuse any other command in a distro setup did not make.
# It downloads about 450 MB and needs about 3 GB free while it runs. Run from the repo root in Git Bash, in a lease window only.
set -euo pipefail
name="${1:-cfdw-setupproof-t9}"
identify="${2:-}"
case "$name" in
  cfdw-setupproof-*) ;;
  *) echo "the scratch name must start with cfdw-setupproof-" >&2; exit 2 ;;
esac
root="$(pwd -W)/.tmp-cfd/setup proof root"
scratch_receipt=".tmp-cfd/setup-exec-receipt.json"
log=".tmp-cfd/setup-exec.log"
mkdir -p .tmp-cfd

# The machine's solver lease (Ruling 333): never beside a solve. Take it only in a window the coordinator grants.
lease_dir=${CFDW_LEASE_DIR:-D:/Projects/CFD-Workbench/.tmp-cfd}
busy="$lease_dir/SOLVER-BUSY"
hold="$lease_dir/JOIN-HOLD"
if [ -e "$busy" ] || [ -e "$hold" ]; then
  echo "the machine is leased: $(cat "$busy" "$hold" 2>/dev/null)" >&2
  exit 2
fi
owner="t9-setup-executor $(date -u +%FT%TZ) live-executor-proof $name"
echo "$owner" > "$busy"
# Release only our own line: a lease another owner wrote since is left alone.
trap 'if [ "$(cat "$busy" 2>/dev/null)" = "$owner" ]; then rm -f "$busy"; fi' EXIT

dotnet build tests/CfdWorkbench.Analysis.Tests -c Release -v q -nologo
CFDW_LIVE_SETUP_EXECUTOR=1 CFDW_SETUP_EXEC_DISTRO="$name" CFDW_SETUP_EXEC_ROOT="$root" CFDW_SETUP_EXEC_RECEIPT="$scratch_receipt" CFDW_SETUP_EXEC_IDENTIFY="$identify" \
  CFD_TEST_ONLY=SetupExecutor_Live \
  tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > "$log" 2>&1 || true
grep -E '^(PASS|FAIL|SKIP) SetupExecutor_Live|^SETUP-EXEC|^SETUP-IDENTIFY' "$log" || true
# The receipt is named after the processor the product's survey recorded, never the shell's environment (PROCESSOR-FROM-SHELL).
arch="$(sed -n 's/.*"arch": "\([A-Za-z0-9]*\)".*/\1/p' "$scratch_receipt" | tr '[:upper:]' '[:lower:]')"
receipt="docs/proof/setup-executor/$(date -u +%Y-%m-%d)-${arch:-unknown}.json"
mv "$scratch_receipt" "$receipt"
echo "receipt: $receipt"
grep -q '^PASS SetupExecutor_Live_ScratchName_RunQualifyRemove' "$log"
