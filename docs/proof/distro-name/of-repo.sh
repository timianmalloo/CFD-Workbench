#!/bin/sh
# of-repo.sh <fingerprint> - the "write" half of the guided setup's of.repo step (RouteCatalogue), run as root inside a
# freshly imported distro: fetch OpenFOAM's signing key, refuse it unless its fingerprint is the pinned one, then write the
# signed source for this distro's own processor. The catalogue's "apt-get update" half is run by the caller.
set -eu
want="$1"
arch="$(dpkg --print-architecture)"
mkdir -p /etc/apt/keyrings
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
/usr/bin/curl -fsSL https://dl.openfoam.com/pubkey.gpg -o "$tmp/pubkey.gpg"
got="$(gpg --show-keys --with-colons "$tmp/pubkey.gpg" | awk -F: '$1 == "fpr" { print $10; exit }')"
if [ "$got" != "$want" ]; then
  echo "of-repo: key fingerprint $got is not the pinned $want" >&2
  exit 3
fi
gpg --dearmor < "$tmp/pubkey.gpg" > /etc/apt/keyrings/openfoam-archive-keyring.gpg
echo "deb [arch=$arch signed-by=/etc/apt/keyrings/openfoam-archive-keyring.gpg] https://dl.openfoam.com/repos/deb noble main" \
  > /etc/apt/sources.list.d/openfoam.list
echo "of-repo: arch=$arch fingerprint=$got"
