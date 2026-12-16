#!/usr/bin/env bash
# live-setup-proof.sh [scratch-name] - reproduces the Ruling 339 live setup proof on this computer's processor.
# Runs the opt-in check DistroSetup_Live_ScratchName_DownloadImportInstallSmoke: the guided setup's own adapters download the
# pinned Ubuntu image for this processor and import it under the scratch name, of.repo and of.install run from the catalogue,
# the product launcher runs the smoke, and the scratch distro is unregistered at the end. It downloads about 390 MB and
# needs about 3 GB free while it runs. Run from the repo root in Git Bash. Never run it while a solve needs the disk.
set -euo pipefail
name="${1:-cfdw-setupproof-t6}"
case "$name" in
  cfdw-setupproof-*) ;;
  *) echo "the scratch name must start with cfdw-setupproof-" >&2; exit 2 ;;
esac
# The receipt is named after the processor the product's survey recorded, never the shell's environment: an x64 Git Bash
# emulated on ARM64 reports PROCESSOR_ARCHITECTURE=AMD64 (seen 2026-12-16).
scratch_receipt=".tmp-cfd/setupproof-receipt.json"
log=".tmp-cfd/setupproof.log"
mkdir -p .tmp-cfd

# The machine's solver lease (Ruling 333): never beside a solve. Take it only in a window the coordinator grants.
lease_dir=${CFDW_LEASE_DIR:-D:/Projects/CFD-Workbench/.tmp-cfd}
busy="$lease_dir/SOLVER-BUSY"
hold="$lease_dir/JOIN-HOLD"
if [ -e "$busy" ] || [ -e "$hold" ]; then
  echo "the machine is leased: $(cat "$busy" "$hold" 2>/dev/null)" >&2
  exit 2
fi
owner="t6-distro-name $(date -u +%FT%TZ) live-setup-proof $name"
echo "$owner" > "$busy"
# Release only our own line: a lease another owner wrote since is left alone.
trap 'if [ "$(cat "$busy" 2>/dev/null)" = "$owner" ]; then rm -f "$busy"; fi' EXIT

dotnet build tests/CfdWorkbench.Analysis.Tests -c Release -v q -nologo
CFDW_LIVE_SETUP_PROOF=1 CFDW_SETUP_PROOF_DISTRO="$name" CFDW_SETUP_PROOF_RECEIPT="$scratch_receipt" CFD_TEST_ONLY=DistroSetup_Live \
  tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > "$log" 2>&1 || true
grep -E '^(PASS|FAIL|SKIP) DistroSetup_Live|^SETUP-PROOF' "$log" || true
arch="$(sed -n 's/.*"arch": "\([A-Za-z0-9]*\)".*/\1/p' "$scratch_receipt" | tr '[:upper:]' '[:lower:]')"
receipt="docs/proof/distro-name/$(date -u +%Y-%m-%d)-${arch:-unknown}.json"
mv "$scratch_receipt" "$receipt"
echo "receipt: $receipt"
grep -q '^PASS DistroSetup_Live_ScratchName_DownloadImportInstallSmoke' "$log"
