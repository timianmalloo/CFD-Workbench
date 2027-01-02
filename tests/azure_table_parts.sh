#!/usr/bin/env bash
# The fault table of the Azure command in parts, one after the other, each as a heavy step of its own (at most 5 processes).
# usage: azure_table_parts.sh <parts> <folder for the results> [command in front of each part, e.g. bash heavy.sh <session id>]
#        azure_table_parts.sh --part <n> <parts> <folder>   one part alone, as a hosted runner does it (.github/workflows/azure-machine-table.yml)
#        azure_table_parts.sh --sum <parts> <folder>        the sum of parts that ran elsewhere
# CFDW_AZ_TEST names another table: tests.test_azure_machine_run.TheMachineTable is the one of the way with one machine.
# Exit 0 only when every part is there and green, all of the same table, and the parts together reach every call in the source.
set -u
here="$(cd "$(dirname "$0")/.." && pwd)"; only=""; sum=0
case "${1:-}" in --part) only="${2:?part}"; shift 2;; --sum) sum=1; shift;; esac
parts="${1:?parts}"; mkdir -p "${2:?folder}" || exit 2
out="$(cd "$2" && pwd)"; shift 2
bad=0; cd "$here" || exit 2
if [ "$sum" -eq 0 ]; then
  . "$here/tools/py-resolve.sh"
  py_resolve || exit 2
  rm -f "$out"/part-*
  for n in ${only:-$(seq "$parts")}; do
    export CFDW_AZ_PART="$n/$parts" CFDW_AZ_TABLE="$(cygpath -m "$out" 2>/dev/null || echo "$out")/part-$n.txt"
    # shellcheck disable=SC2086
    "$@" $PY_RESOLVED -m unittest "${CFDW_AZ_TEST:-tests.test_azure_burst.OneWrongAnswerAtEveryCall}" > "$out/part-$n.log" 2>&1 || bad=1
    if [ -s "$out/part-$n.txt" ]; then head -n 1 "$out/part-$n.txt"; else echo "part $n gave no table"; tail -n 20 "$out/part-$n.log"; bad=1; fi
  done
  [ -n "$only" ] && { sed -n '2,40p' "$out/part-$only.txt" 2>/dev/null | grep -v '^reached '; exit "$bad"; }
fi
files=()
for n in $(seq "$parts"); do
  if [ -s "$out/part-$n.txt" ]; then files+=("$out/part-$n.txt"); else echo "part $n is missing"; bad=1; fi
done
[ "${#files[@]}" -gt 0 ] || exit 1
awk -v parts="$parts" -v bad="$bad" '
  FNR == 1 { split($0, w, ","); key = w[5]; split($0, w, " "); cells += w[1]; breaks += w[3]; sites = w[5]; if (n++ && key != first) other = 1; first = key; next }
  /^reached / { reached[$2] = 1; next }
  { print }
  END { for (r in reached) got++
        printf "TABLE: %d cells, %d breaks, %d of %d call sites reached, %d of %d parts%s\n", cells, breaks, got, sites, n, parts, other ? ", NOT OF ONE TABLE" : ""
        exit !(bad == 0 && breaks == 0 && got == sites && n == parts && !other) }' "${files[@]}"
