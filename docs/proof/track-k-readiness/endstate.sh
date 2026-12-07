#!/usr/bin/env bash
# Track K end state, in order on a quiet machine: 10 targeted reruns of the checks not yet triaged, 3 consecutive
# readiness rings, then the full gate. Usage: endstate.sh <branch tree>
set -uo pipefail
tree=$1
here=$(dirname "$0")
out="$(cd "$here/../../.." && pwd)/.tmp-tests/track-k"
bash "$here/rings.sh" 10 tri "ContextMenu_MakeAnchor_,PlanCanvas_CrossingMarker_,Analysis_FourViews_,SectionStep_Refused_" "$tree=branch"
bash "$here/rings.sh" 3 end - "$tree=branch"
cd "$tree" || exit 2
bash tools/run-tests.sh > "$out/run-tests.log" 2>&1
echo "run-tests exit $?" >> "$out/run-tests.log"
echo "ENDSTATE-DONE"
