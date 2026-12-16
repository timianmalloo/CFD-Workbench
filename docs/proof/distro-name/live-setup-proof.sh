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
# The native processor, also when Git Bash itself runs emulated (PROCESSOR_ARCHITEW6432 is then set).
arch="$(echo "${PROCESSOR_ARCHITEW6432:-$PROCESSOR_ARCHITECTURE}" | tr '[:upper:]' '[:lower:]')"
receipt="docs/proof/distro-name/$(date -u +%Y-%m-%d)-${arch}.json"
log=".tmp-cfd/setupproof.log"
mkdir -p .tmp-cfd
dotnet build tests/CfdWorkbench.Analysis.Tests -c Release -v q -nologo
CFDW_LIVE_SETUP_PROOF=1 CFDW_SETUP_PROOF_DISTRO="$name" CFDW_SETUP_PROOF_RECEIPT="$receipt" CFD_TEST_ONLY=DistroSetup_Live \
  tests/CfdWorkbench.Analysis.Tests/bin/Release/net10.0/CfdWorkbench.Analysis.Tests.exe --harness > "$log" 2>&1 || true
grep -E '^(PASS|FAIL|SKIP) DistroSetup_Live|^SETUP-PROOF' "$log" || true
echo "receipt: $receipt"
grep -q '^PASS DistroSetup_Live_ScratchName_DownloadImportInstallSmoke' "$log"
