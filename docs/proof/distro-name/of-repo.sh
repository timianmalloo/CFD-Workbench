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
# A signed-by keyring trusts every key in it, so the file must hold exactly one key (no second primary key, no subkey) and be
# byte for byte the pinned ring (RouteCatalogue.OpenFoamKeyringSha256): a key behind the real one is refused (T9 security review).
keys="$(gpg --show-keys --with-colons "$tmp/pubkey.gpg" | awk -F: '$1 == "pub" || $1 == "sub"' | wc -l)"
if [ "$keys" != 1 ]; then
  echo "of-repo: the key file holds $keys keys; setup writes exactly one" >&2
  exit 3
fi
got="$(gpg --show-keys --with-colons "$tmp/pubkey.gpg" | awk -F: '$1 == "fpr" { print $10; exit }')"
if [ "$got" != "$want" ]; then
  echo "of-repo: key fingerprint $got is not the pinned $want" >&2
  exit 3
fi
gpg --dearmor < "$tmp/pubkey.gpg" > "$tmp/ring.gpg"
ring_sha="$(sha256sum "$tmp/ring.gpg" | cut -d ' ' -f 1)"
if [ "$ring_sha" != 6d17d37b82fc840b8a5c767545703df7264cfa3e30f9cf74556ebb124bda1a93 ]; then
  echo "of-repo: key ring sha256 $ring_sha is not the pinned one" >&2
  exit 3
fi
install -m 0644 "$tmp/ring.gpg" /etc/apt/keyrings/openfoam-archive-keyring.gpg
echo "deb [arch=$arch signed-by=/etc/apt/keyrings/openfoam-archive-keyring.gpg] https://dl.openfoam.com/repos/deb noble main" \
  > /etc/apt/sources.list.d/openfoam.list
echo "of-repo: arch=$arch fingerprint=$got"
