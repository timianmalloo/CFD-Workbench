#!/bin/sh
# Installs the packages of the bundle on the computer of a burst run, as root, and then proves that the set is whole. It is part of the bundle, so its own hash was
# checked before it runs. usage: install.sh <folder of the bundle> <file for the packages in another version>
# Exit 74: something is missing, so nothing is solved. The file gets one line for each package that is newer than the bundle's: name, version of the bundle, version here.
set -eu
cd "$1"; others="$2"; : > "$others"
files="$(cut -c67- manifest.sha256 | grep '[.]deb$')"
lacks() { echo "install.sh: $*"; exit 74; }
status() { dpkg-query --show --showformat='${Status} ${Version}' "$1" 2>/dev/null || echo "not there"; }

if ! dpkg --install --refuse-downgrade --skip-same-version $files; then
  # The image of a day can hold a sister of a package in another small update, and Ubuntu asks for the very same one. Then the packages of the bundle that were unpacked are
  # configured all the same, each by its name: whatever else waits on this computer is not touched. The checks below decide, and not the success of this step.
  echo "install.sh: the strict install did not end well, so the packages of the bundle are configured by name"
  waiting=""
  for file in $files; do
    name="$(dpkg-deb --field "$file" Package)"
    case "$(status "$name")" in "install ok unpacked "*|"install ok half-configured "*) waiting="$waiting $name" ;; esac
  done
  [ -z "$waiting" ] || dpkg --configure --force-depends $waiting || echo "install.sh: configure ended with $?"
fi

for file in $files; do
  name="$(dpkg-deb --field "$file" Package)"; version="$(dpkg-deb --field "$file" Version)"; here="$(status "$name")"
  case "$here" in "install ok installed "*) here="${here#install ok installed }" ;; *) lacks "$name is not installed" ;; esac
  [ "$here" != "$version" ] || continue
  case "$name" in openfoam*) lacks "$name is there in another version" ;; esac
  dpkg --compare-versions "$here" gt "$version" || lacks "$name is older than the one of the bundle"
  echo "$name $version $here" >> "$others"
done

# A need outside the bundle that the forced step passed over shows here: each program of a solve must find all its libraries. It is asked as a user with no rights.
for program in blockMesh checkMesh decomposePar simpleFoam reconstructPar; do
  found="$(setpriv --reuid=nobody --regid=nogroup --clear-groups --no-new-privs --bounding-set=-all /usr/bin/openfoam2512 sh -c 'ldd "$(command -v '"$program"')"' 2>&1)" || lacks "$program cannot be looked at"
  case "$found" in *"not found"*|"") lacks "$program does not find all its libraries" ;; esac
done
echo "install.sh: each package of the bundle is installed; $(wc -l < "$others") newer than the bundle's"
