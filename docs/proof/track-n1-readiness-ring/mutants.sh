#!/usr/bin/env bash
# Track N1 evidence (C3): two mutants of tools/readiness-ring.sh must fail its --self-test. Run from the repo root:
#
#   bash docs/proof/track-n1-readiness-ring/mutants.sh
#
# Each mutant is a temporary copy beside the original (so it sources tools/join-ring.sh the same way), run with
# --self-test, then deleted; nothing is committed. Exit 0 only when both mutants are killed.
src=tools/readiness-ring.sh
m1=tools/_mutant-filter.sh; m2=tools/_mutant-log.sh
# Mutant 1: the known-failures filter removed (every FAIL is new).
sed 's/if \[ -n "\$name" \] && printf .%s\\n. "\$names" | grep -qxF -e "\$name"; then/if false; then/' "$src" > "$m1"
# Mutant 2: the log check removed (no missing-log check, no end-marker check).
grep -v -e 'no ring log at' -e 'no end marker (SPLIT-PARTS)' "$src" > "$m2"
survived=0
for m in "$m1" "$m2"; do
  echo "== $m: $(diff "$src" "$m" | grep -c '^[<>]') changed lines"
  if bash "$m" --self-test > "$m.out" 2>&1; then echo "SURVIVED"; survived=$((survived + 1)); fi
  grep -e 'SELFTEST FAIL' -e '^SELFTEST [0-9]' "$m.out"
  rm -f "$m.out"
done
rm -f "$m1" "$m2"
exit "$survived"
