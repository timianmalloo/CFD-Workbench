#!/usr/bin/env bash
# Track V evidence (D3): three mutants of tools/readiness-ring.sh must fail its --self-test. Run from the repo root:
#
#   bash docs/proof/track-v-join-hardening/mutants.sh
#
# Each mutant is a temporary copy beside the original (so it sources tools/join-ring.sh the same way), run with
# --self-test, then deleted; nothing is committed. Exit 0 only when every mutant is killed.
src=tools/readiness-ring.sh
m1=tools/_mutant-no-timeout.sh; m2=tools/_mutant-env-n.sh; m3=tools/_mutant-no-group-kill.sh
# Mutant 1: the timeout removed (the limit never fires; the step waits for the harness however long it runs).
sed 's|readiness_kill_tree "$pid"; wait "$pid" 2> /dev/null; READINESS_TIMED_OUT=1; return 1|:|' "$src" > "$m1"
# Mutant 2: N read from the environment.
sed 's/^READINESS_TIMEOUT_S=420$/READINESS_TIMEOUT_S=${READINESS_TIMEOUT_S:-420}/' "$src" > "$m2"
# Mutant 3: only the Windows tree kill; the process-group kill removed.
grep -v 'kill -9 -- "-\$pid"' "$src" > "$m3"
survived=0
for m in "$m1" "$m2" "$m3"; do
  echo "== $m: $(diff "$src" "$m" | grep -c '^[<>]') changed lines"
  start=$SECONDS
  if bash "$m" --self-test > "$m.out" 2>&1; then echo "SURVIVED"; survived=$((survived + 1)); fi
  grep -e 'SELFTEST FAIL' -e '^SELFTEST [0-9]' "$m.out"
  echo "self-test took $((SECONDS - start)) s"
  rm -f "$m.out"
done
rm -f "$m1" "$m2" "$m3"
exit "$survived"
