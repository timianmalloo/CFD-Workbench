#!/usr/bin/env bash
# run.sh: measures the geometry of the 88 family wings again (geometry.tsv) and classifies them (classes.tsv). No mesh, no WSL.
# HEAVY may hold the command that takes a slot. Exit: 0 all done, 1 the build, the measure or a rule failed.
set -u
here=$(cd "$(dirname "$0")" && pwd)
command -v cygpath > /dev/null && here=$(cygpath -m "$here")
mkdir -p "$here/trials"
${HEAVY:-} dotnet build "$here/measure" -c Release -nologo -v q -nodeReuse:false || exit 1
${HEAVY:-} dotnet "$here/measure/bin/Release/net10.0/CfdWorkbench.Core.Tests.dll" "$here/geometry.tsv" "$here/trials" || exit 1
${PYTHON:-python} "$here/classify.py" write
