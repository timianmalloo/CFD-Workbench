#!/usr/bin/env bash
# Track V evidence (D1), Windows Git bash only: the readiness step's timeout kills a native process tree. Run from the
# repo root:
#
#   bash docs/proof/track-v-join-hardening/native-tree-kill.sh <out-dir>
#
# A native stub (cmd.exe starting `ping -n 600 127.0.0.1`, about 600 s) runs under readiness_run_bounded with a 5 s
# limit. PING.EXE is the bash subshell's grandchild. The script records its PID while it runs, then asks tasklist for
# that PID after the timeout. Exit 0 only when the run timed out and the PID is gone.
out="${1:?usage: native-tree-kill.sh <out-dir>}"
mkdir -p "$out"
. tools/readiness-ring.sh
if tasklist //FI "IMAGENAME eq PING.EXE" //FO CSV //NH | grep -qi 'ping.exe'; then echo "a PING.EXE is already running; stop it first"; exit 2; fi
( sleep 3; tasklist //FI "IMAGENAME eq PING.EXE" //FO CSV //NH > "$out/ping-during.csv" ) &
watcher=$!
start=$SECONDS
readiness_run_bounded 5 "$out/stub.log" "$PWD" cmd //c "ping -n 600 127.0.0.1"
status=$?
echo "run returned $status after $((SECONDS - start)) s; READINESS_TIMED_OUT=$READINESS_TIMED_OUT"
wait "$watcher"
pid=$(awk -F'","' 'NR == 1 { print $2 }' "$out/ping-during.csv")
echo "grandchild PING.EXE while running: $(cat "$out/ping-during.csv")"
echo "tasklist //FI \"PID eq $pid\" after the timeout:"
tasklist //FI "PID eq $pid" | tee "$out/ping-after.txt"
[ "$READINESS_TIMED_OUT" -eq 1 ] && [ -n "$pid" ] && ! grep -qi 'ping.exe' "$out/ping-after.txt"
