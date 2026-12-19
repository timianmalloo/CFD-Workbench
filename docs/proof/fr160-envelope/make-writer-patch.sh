#!/usr/bin/env bash
# Writes checkmesh-writer.patch: the probe-only polyMesh writer (kept out of the committed harness: it creates files and reads the
# environment, which the STORE-SUBSET rule keeps out of StructuredWingMeshTests.cs). Usage: make-writer-patch.sh <file-with-writer>
set -euo pipefail
cd "$(dirname "$0")/../../.."
target=tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs
git diff --no-index -- "$target" "$1" | sed -e "s#^+++ b/.*#+++ b/$target#" -e "s#^diff --git .*#diff --git a/$target b/$target#" \
  > docs/proof/fr160-envelope/checkmesh-writer.patch || true
git apply --check docs/proof/fr160-envelope/checkmesh-writer.patch
echo "patch ok: $(grep -c '^+' docs/proof/fr160-envelope/checkmesh-writer.patch) added lines"
