#!/usr/bin/env bash
# SU2 8.5.0 for Linux with OpenMP threads, without MPI, TecIO and CGNS (so without HDF5). Ubuntu 24.04.
#   bash build.sh packages                           install the pinned Ubuntu packages (needs the network)
#   bash build.sh /absolute/workdir                  build from the SU2 project's repositories
#   bash build.sh /absolute/workdir /absolute/su2-8.5.0-source.tar.gz
# The third form builds from the released source archive and needs no network once the packages are installed.
set -Eeuo pipefail
umask 022
export LC_ALL=C TZ=UTC SOURCE_DATE_EPOCH=946684800

SU2_COMMIT=12eb826f049ef7f67df974dfcb44cf36ee07c0f8
CASES_COMMIT=790c80ec5b543487b5f8ecf8bb0f0e4d2cc67f3f
PREFIX=/opt/cfdw/su2-8.5.0
PACKAGES=(
  binutils=2.42-4ubuntu2.12 libc6-dev=2.39-0ubuntu8.14
  build-essential=12.10ubuntu1 gcc-13=13.3.0-6ubuntu2~24.04.2 g++-13=13.3.0-6ubuntu2~24.04.2
  libgcc-13-dev=13.3.0-6ubuntu2~24.04.2 libstdc++-13-dev=13.3.0-6ubuntu2~24.04.2
  libgcc-s1=14.2.0-4ubuntu2~24.04.2 libstdc++6=14.2.0-4ubuntu2~24.04.2 libgomp1=14.2.0-4ubuntu2~24.04.2
  python3=3.12.3-0ubuntu2.1 git=1:2.43.0-1ubuntu7.5 git-man=1:2.43.0-1ubuntu7.5 ca-certificates=20261130ubuntu0.24.04.1
  pkg-config=1.8.1-2build1 make=4.3-4.1build2 tar=1.35+dfsg-3ubuntu0.5 gzip=1.12-1ubuntu3.2
  coreutils=9.4-3ubuntu6.3 zlib1g-dev=1:1.3.dfsg-3.1ubuntu2.3 zlib1g=1:1.3.dfsg-3.1ubuntu2.3
)

fail() { printf 'FAIL: %s\n' "$*" >&2; return 1; }
trap 'rc=$?; printf "FAIL: build (exit %s) at line %s: %s\n" "$rc" "$LINENO" "$BASH_COMMAND" >&2; exit "$rc"' ERR
step() {
  local label=$1 rc; shift
  printf 'STEP: %s\n' "$label"
  if "$@"; then return 0; else rc=$?; printf 'FAIL: %s (exit %s)\n' "$label" "$rc" >&2; return "$rc"; fi
}
json_string() { python3 -c 'import json,sys; print(json.dumps(sys.argv[1]))' "$1"; }
sha() { sha256sum "$1" | awk '{print $1}'; }

usage='usage: bash build.sh packages | bash build.sh /absolute/workdir [/absolute/source.tar.gz]'
if (( $# < 1 || $# > 2 )) || [[ $1 != packages && $1 != /* ]]; then fail "$usage"; exit 2; fi
work=$1
source_archive=${2:-}
if [[ -n $source_archive && ( $source_archive != /* || ! -f $source_archive ) ]]; then fail "$usage"; exit 2; fi
processor=$(uname -m)
case $processor in x86_64) cpu=x86-64 ;; aarch64) cpu=armv8-a ;; *) fail "unsupported processor: $processor"; exit 2 ;; esac
if [[ ! -f /etc/os-release ]]; then fail 'Ubuntu 24.04 is required'; exit 2; fi
# shellcheck disable=SC1091
. /etc/os-release
if [[ $ID != ubuntu || $VERSION_ID != 24.04 ]]; then fail "Ubuntu 24.04 is required (got $ID $VERSION_ID)"; exit 2; fi
if [[ ! ${JOBS:-4} =~ ^[0-9]+$ ]] || (( ${JOBS:-4} < 1 || ${JOBS:-4} > 32 )); then fail 'JOBS must be 1..32'; exit 2; fi

as_root() { if (( EUID == 0 )); then "$@"; else sudo -n "$@"; fi; }
installed() {
  local package name version
  for package in "${PACKAGES[@]}"; do
    name=${package%%=*}; version=${package#*=}
    [[ $(dpkg-query -W -f='${Version}' "$name" 2>/dev/null) == "$version" ]] || return 1
  done
}
packages() {
  if installed; then printf 'PACKAGES: every pinned version is installed\n'; return 0; fi
  as_root env DEBIAN_FRONTEND=noninteractive apt-get update || return $?
  as_root env DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends --allow-downgrades "${PACKAGES[@]}" || return $?
  local package name version
  for package in "${PACKAGES[@]}"; do
    name=${package%%=*}; version=${package#*=}
    if [[ $(dpkg-query -W -f='${Version}' "$name") != "$version" ]]; then
      fail "$name did not install $version"; return 1
    fi
  done
}

fetch() {
  local url=$1 pin=$2 dir=$3
  git init -q "$dir" || return $?
  git -C "$dir" remote add origin "$url" || return $?
  if [[ $dir == "$work/testcases" ]]; then
    git -C "$dir" config core.sparseCheckout true || return $?
    git -C "$dir" config core.sparseCheckoutCone false || return $?
    git -C "$dir" config remote.origin.promisor true || return $?
    git -C "$dir" config remote.origin.partialclonefilter blob:none || return $?
    printf '/euler/naca0012/\n' > "$dir/.git/info/sparse-checkout" || return $?
    git -C "$dir" fetch -q --depth 1 --filter=blob:none origin "$pin" || return $?
  else
    git -C "$dir" fetch -q --depth 1 origin "$pin" || return $?
  fi
  local got
  got=$(git -C "$dir" rev-parse FETCH_HEAD) || return $?
  if [[ $got != "$pin" ]]; then fail "$url: got $got, expected $pin"; return 1; fi
  git -C "$dir" checkout -q --detach FETCH_HEAD || return $?
  got=$(git -C "$dir" rev-parse HEAD) || return $?
  if [[ $got != "$pin" ]]; then fail "$url: checkout $got, expected $pin"; return 1; fi
  if [[ $dir == "$work/source" ]]; then
    git -C "$dir" submodule update --init --recursive || return $?
    verify_submodules || return $?
  fi
}
verify_submodules() {
  local status
  status=$(git -C "$work/source" submodule status --recursive) || return $?
  if [[ -z $status ]] || grep -Eq '^[[:space:]]*[-+U]' <<< "$status"; then
    fail "uninitialized, modified or conflicting SU2 submodule: $status"; return 1
  fi
  printf '%s\n' "$status"
}
unpack() {
  mkdir "$work/source" || return $?
  tar -xzf "$source_archive" -C "$work/source" --strip-components=1 || return $?
}
# SU2's meson.build asks for its Python tools, its unit tests and their library. No program needs them, and the released
# source archive does not hold them. Both builds, from the repositories and from the archive, leave them out here.
leave_out() {
  local line count file=$work/source/meson.build
  for line in "catch2_dep = declare_dependency(include_directories: 'externals/catch2/')" "subdir('SU2_PY')" "subdir('UnitTests')"; do
    count=$(grep -cxF -- "$line" "$file") || true
    if [[ $count != 1 ]]; then fail "meson.build holds this line $count times, expected one: $line"; return 1; fi
    grep -vxF -- "$line" "$file" > "$work/meson.build.new" || return $?
    cat "$work/meson.build.new" > "$file" || return $?
    rm "$work/meson.build.new" || return $?
  done
}
setup() {
  export CC=/usr/bin/gcc-13 CXX=/usr/bin/g++-13
  export CFLAGS="-ffile-prefix-map=$work=. -fdebug-prefix-map=$work=. -fmacro-prefix-map=$work=."
  # Known fault of SU2 8.5.0 without CGNS: SU2_CFD/src/interfaces/fsi/CFlowTractionInterface.cpp:34 includes
  # ../../../Common/include/... , one folder short from where it lies, and was found only through an include
  # directory of CGNS. This one also lies three folders under the root. Relative to the build folder, so no path of
  # this machine reaches the programs. The source is not changed.
  export CXXFLAGS="$CFLAGS -I../source/SU2_CFD/src/interfaces"
  (cd "$work/source" && ./meson.py setup "$work/build" -Dwith-mpi=disabled -Dwith-omp=true -Denable-tecio=false -Denable-cgns=false -Dcpu-arch="$cpu" --prefix="$PREFIX") || return $?
  python3 -c 'import json,sys; o={x["name"]: x["value"] for x in json.load(open(sys.argv[1]))}; want={"with-mpi": "disabled", "with-omp": True, "enable-tecio": False, "enable-cgns": False, "cpu-arch": sys.argv[2]}; got={k: o[k] for k in want}; print("OPTIONS:", got); sys.exit(got != want)' "$work/build/meson-info/intro-buildoptions.json" "$cpu" || return $?
}
install() {
  mkdir -p "$work/stage" || return $?
  (cd "$work/source" && DESTDIR="$work/stage" ./ninja -v -C "$work/build" -j "${JOBS:-4}" install) 2>&1 | tee "$work/link.log" || return $?
  if [[ ! -x $work/stage$PREFIX/bin/SU2_CFD || -L $work/stage$PREFIX/bin/SU2_CFD ]]; then
    fail 'SU2_CFD missing, not executable or a link'; return 1
  fi
  local programs
  programs=$(cd "$work/stage$PREFIX" && find . -type f -print | sort | tr '\n' ' ') || return $?
  if [[ $programs != './bin/SU2_CFD ./bin/SU2_DEF ./bin/SU2_DOT ./bin/SU2_GEO ./bin/SU2_SOL ' ]]; then
    fail "the build installed other files than the five programs: $programs"; return 1
  fi
  local links
  links=$(find "$work/stage" -type l -print) || return $?
  if [[ -n $links ]]; then fail "stage contains links: $links"; return 1; fi
}
# The terms travel with the programs: the licence texts as SU2's source tree holds them, and who wrote what.
notice() {
  local to=$work/stage$PREFIX/share/licenses from=$work/source text
  mkdir -p "$to/SU2" "$to/Eigen" "$to/CLI11" "$to/MEL" || return $?
  for text in COPYING LICENSE.md; do cat "$from/$text" > "$to/SU2/$text" || return $?; done
  for text in README MPL2 BSD LGPL APACHE GPL; do
    cat "$from/externals/eigen/COPYING.$text" > "$to/Eigen/COPYING.$text" || return $?
  done
  cat "$from/externals/CLI11/LICENSE" > "$to/CLI11/LICENSE" || return $?
  cat "$from/externals/mel/LICENSE" > "$to/MEL/LICENSE" || return $?
  printf '%s\n' \
    'SU2 8.5.0 for Linux with threads, built by the CFD-Workbench project. This is not an official SU2 release.' \
    '' \
    'SU2 (the programs in bin): GNU LGPL version 2.1 or later, texts in SU2. Copyright 2012-2026, SU2 Contributors.' \
    'MEL (Pedro Gomes): the MEL library is used in these programs; it and its use are covered by the GNU LGPL version 3,' \
    '  text in MEL/LICENSE, and the GNU GPL version 3 that it builds on, text in Eigen/COPYING.GPL.' \
    'Eigen: MPL 2.0, parts BSD, LGPL 2.1 and Apache 2.0, texts in Eigen. Its source is in the source archive named below.' \
    'CLI11: BSD-3-Clause, text in CLI11/LICENSE.' \
    '' \
    'The release that this archive comes from also holds THIRD-PARTY-LICENSES.txt, which names the smaller parts by other' \
    'authors, and su2-8.5.0-source.tar.gz, the source of these programs with the recipe of this build.' \
    'There is no warranty.' > "$to/NOTICE.txt" || return $?
}
pack() {
  (cd "$work/stage" && find . -print0 | sort -z | tar --null --no-recursion -T - --format=gnu --mtime=@946684800 --owner=0 --group=0 --numeric-owner -cf - | gzip -n -9 > "$work/$archive.part") || return $?
  mv "$work/$archive.part" "$work/$archive" || return $?
}
package_json() {
  local p name version sep=; printf '{'
  for p in "${PACKAGES[@]}"; do
    name=${p%%=*}; version=$(dpkg-query -W -f='${Version}' "$name") || return $?
    printf '%s%s:%s' "$sep" "$(json_string "$name")" "$(json_string "$version")"; sep=,
  done
  printf '}'
}
submodule_json() {
  if [[ -n $source_archive ]]; then printf '{}'; return 0; fi
  local h p rest sep=; printf '{'
  while read -r h p rest; do
    h=${h#[+-]}; printf '%s%s:%s' "$sep" "$(json_string "$p")" "$(json_string "$h")"; sep=,
  done < <(git -C "$work/source" submodule status --recursive)
  printf '}'
}
record() {
  local cxx cc archive_hash binary_hash size
  cxx=$(/usr/bin/g++-13 --version | sed -n '1p') || return $?
  cc=$(/usr/bin/gcc-13 --version | sed -n '1p') || return $?
  archive_hash=$(sha "$work/$archive") || return $?
  binary_hash=$(sha "$work/stage$PREFIX/bin/SU2_CFD") || return $?
  size=$(stat -c %s "$work/$archive") || return $?
  printf '{\n  "processor":%s,\n  "compiler":%s,\n  "c_compiler":%s,\n  "package_versions":%s,\n  "su2_commit":%s,\n  "testcases_commit":%s,\n  "submodules":%s,\n  "archive":%s,\n  "archive_sha256":%s,\n  "su2_cfd_sha256":%s,\n  "seconds":%s,\n  "size":%s,\n  "runner_image":%s\n}\n' \
    "$(json_string "$processor")" "$(json_string "$cxx")" "$(json_string "$cc")" \
    "$(package_json)" "$(json_string "$SU2_COMMIT")" "$(json_string "$CASES_COMMIT")" "$(submodule_json)" \
    "$(json_string "$archive")" "$(json_string "$archive_hash")" "$(json_string "$binary_hash")" "$SECONDS" "$size" \
    "$(json_string "${ImageOS:-not recorded} ${ImageVersion:-not recorded}")" > "$work/build.json.part" || return $?
  mv "$work/build.json.part" "$work/build.json" || return $?
}

if [[ $work == packages ]]; then
  step 'Ubuntu package pins' packages
  exit 0
fi
step 'create work directory' mkdir -p "$work"
for entry in source testcases build stage link.log build.json smoke.json; do
  if [[ -e $work/$entry || -L $work/$entry ]]; then fail "refusing existing $work/$entry; use a fresh workdir"; exit 2; fi
done
archive=su2-8.5.0-omp-$processor.tar.gz
if [[ -e $work/$archive || -L $work/$archive ]]; then fail "refusing existing $work/$archive"; exit 2; fi
step 'Ubuntu package pins' packages
if [[ -n $source_archive ]]; then
  step 'unpack the source archive' unpack
else
  step 'fetch and check SU2 and recursive submodules' fetch https://github.com/su2code/SU2.git "$SU2_COMMIT" "$work/source"
  step 'fetch and check pinned SU2 TestCases' fetch https://github.com/su2code/TestCases.git "$CASES_COMMIT" "$work/testcases"
fi
step 'leave the Python tools and the unit tests out of the build' leave_out
step 'configure SU2 with OpenMP and without MPI, TecIO or CGNS' setup
step 'install SU2 into DESTDIR' install
step 'put the licence texts beside the programs' notice
step 'pack sorted names, fixed time and owner 0' pack
step 'record build metadata' record
printf 'BUILD: %s\n' "$work/$archive"
cat "$work/build.json"
