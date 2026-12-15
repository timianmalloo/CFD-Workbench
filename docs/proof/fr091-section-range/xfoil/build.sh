#!/bin/sh
# Build the official XFOIL 6.99 in WSL Ubuntu-24.04 (never the solver distro), from the hash-pinned MIT tarball
# SPIKE-ANA-1 used (docs/proof/spike-ana-1/xfoil/build.sh). Run from the repo root, inside Ubuntu-24.04:
#   wsl -d Ubuntu-24.04 -- sh docs/proof/fr091-section-range/xfoil/build.sh
# Needs gfortran, make and libx11-dev from Ubuntu's own archive (as root: apt-get install -y gfortran make libx11-dev).
# The build goes to .tmp-cfd/xfoil (git-ignored); nothing it writes is committed.
set -eu
work="$PWD/.tmp-cfd/xfoil"
mkdir -p "$work/bin"
tarball="$work/xfoil6.99.tgz"
[ -f "$tarball" ] || curl -L --fail --show-error --silent -o "$tarball" https://web.mit.edu/drela/Public/web/xfoil/xfoil6.99.tgz
echo "5c0250643f52ce0e75d7338ae2504ce7907f2d49a30f921826717b8ac12ebe40  $tarball" | sha256sum -c -
rm -rf "$work/Xfoil"
tar -xzf "$tarball" -C "$work"
# The case-insensitive NTFS checkout holds the Xfoil source folder, so the binary is copied into bin/, never beside it.
cp "$work/Xfoil/plotlib/config.make.gfortranDP" "$work/Xfoil/plotlib/config.make"
make -C "$work/Xfoil/plotlib" FFLAGS='-O2 -fdefault-real-8' CFLAGS='-O2 -DUNDERSCORE' > "$work/plotlib-build.log" 2>&1
make -C "$work/Xfoil/bin" -f Makefile_gfortran xfoil \
  BINDIR="$work/bin" INSTALLCMD='cp' PLTLIB='-lX11' \
  FFLAGS='-O2 -fdefault-real-8 -fallow-argument-mismatch' \
  FFLOPT='-O2 -fdefault-real-8 -fallow-argument-mismatch' > "$work/xfoil-build.log" 2>&1
gfortran --version | head -1 > "$work/toolchain.txt"
sha256sum "$work/Xfoil/bin/xfoil" >> "$work/toolchain.txt"
cat "$work/toolchain.txt"
