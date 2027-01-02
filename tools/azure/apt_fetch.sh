#!/bin/sh
# Downloads packages of Ubuntu 24.04 for amd64 with apt, which checks the signature of the archive. usage: apt_fetch.sh <folder> <name=version>...
# It installs nothing and needs no root: lists, cache and state live in a folder of its own, so the settings of this system are neither read nor changed.
set -eu
out="$1"; shift
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
mkdir -p "$t/state/lists/partial" "$t/cache/archives/partial" "$t/files"
key=/usr/share/keyrings/ubuntu-archive-keyring.gpg
for suite in noble noble-updates noble-security; do
  echo "deb [arch=amd64 signed-by=$key] http://archive.ubuntu.com/ubuntu $suite main universe"
done > "$t/sources.list"
: > "$t/status"
apt() {
  apt-get -q -o APT::Architecture=amd64 -o APT::Architectures=amd64 -o Dir::Etc::SourceList="$t/sources.list" -o Dir::Etc::SourceParts=/dev/null -o Dir::State="$t/state" \
    -o Dir::State::status="$t/status" -o Dir::Cache="$t/cache" -o APT::Get::List-Cleanup=0 -o Acquire::Languages=none "$@"
}
apt update > "$t/update.log" 2>&1 || { tail -n 5 "$t/update.log"; exit 1; }
grep -q '^[WE]: ' "$t/update.log" && { grep '^[WE]: ' "$t/update.log" | head -n 5; exit 1; }
cd "$t/files"
apt download "$@" > "$t/download.log" 2>&1 || { tail -n 5 "$t/download.log"; exit 1; }
cp ./*.deb "$out/"
