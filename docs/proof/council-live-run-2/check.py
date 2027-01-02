"""Applies the pass rule of the second live council run to a stored report.

Usage: check.py <council.json> | check.py --self-test
Exit 0: pass. Exit 1: not a pass. Exit 2: not a pass, and the only reason is that the person dropped a model.

The rule was written before the run (README.md). This program reads the report only; it sends nothing.
"""
import json
import sys
from collections import defaultdict
from pathlib import Path

STAGES = ("open", "collaborate", "disconfirm")
MODELS = ("claude-fable-5-2", "gpt-6.3-astra", "gemini-4-carbon", "grok-4.7")
FIRST_RUN = "cr-8cdf855f565b36d1ea2a03977f657d80"
SKIPPED = "WING-COUNCIL-SEAT-SKIPPED"
# These two report the thinking beside the answer; the others count it inside the output.
THINKING_BESIDE = ("gemini-4-carbon", "grok-4.7")


def tokens(attempt: dict, model: str) -> tuple[int, int]:
    """Thinking and all output of one request, in tokens; what the provider did not report counts as 0."""
    output, thinking = (attempt.get(key) if isinstance(attempt.get(key), int) else 0 for key in ("usageOutputTokens", "usageThoughtsTokens"))
    return thinking, output + (thinking if model in THINKING_BESIDE else 0)


def longest(attempts: list[dict], key: str) -> str:
    values = [a[key] for a in attempts if isinstance(a.get(key), (int, float))]
    return f"{max(values):,.0f} s" if values else "not recorded"


def judge(report: dict) -> int:
    model = {seat["seatId"]: seat["modelId"] for seat in report["seats"]}
    answers, checks, mends, attempts, dropped = set(), {}, defaultdict(list), defaultdict(list), set()
    for fact in report["facts"]:
        data, stage = fact["data"], fact["stage"]
        key = (data.get("seat"), stage)
        if data.get("code") == SKIPPED and data.get("seat") in model:
            dropped.add(data["seat"])
        if fact["kind"] == "model-answer":
            answers.add(key)
        elif fact["kind"] == "draft-assessment":
            checks[key] = bool(data["certified"])
        elif fact["kind"] == "draft-mend":
            mends[key].append(data)
        elif fact["kind"] == "attempt":
            attempts[data.get("seat")].append(data)

    owed = [(seat, stage) for seat in model for stage in STAGES if (seat, stage) not in answers]
    closing = [model[seat] for seat, stage in answers if stage == "converge"]
    certified = sum(checks.values())
    mode, run = report.get("versions", {}).get("mode", "not recorded"), report.get("runId")
    rules = [
        ("a run of its own", bool(run) and run != FIRST_RUN, "this is the first run" if run == FIRST_RUN else str(run)),
        ("a native review", mode == "native-source", mode),
        ("the four named models", sorted(model.values()) == sorted(MODELS), ", ".join(model.values())),
        ("every model answers in the three rounds", not owed, ", ".join(f"{model[s]} ({stage})" for s, stage in owed) + " missing" if owed else "none missing"),
        ("at least one certified draft", certified >= 1, f"{certified} of {len(checks)}"),
        ("one closing answer", len(closing) == 1, ", ".join(closing) or "none"),
    ]
    for name, passed, detail in rules:
        print(f"{'PASS' if passed else 'FAIL'}  {name}: {detail}")
    failed = [name for name, passed, _ in rules if not passed]
    by_choice = failed == [rules[3][0]] and all(seat in dropped for seat, _ in owed)
    if dropped:
        print(f"\nThe person dropped {', '.join(sorted(model[s] for s in dropped))}." +
              (" That is the person's choice and no error of the run, but it is not a full council." if by_choice else ""))

    print("\n| Model | Drafts | Certified before a mend | Certified after | Mends | Changes outside the fault | Cut replies "
          "| Longest reply (tokens) | Thinking share | Longest wait | Longest wait for text | Cost (dollars) |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|")
    for seat, name in model.items():
        drafts, tries = [key for key in checks if key[0] == seat], attempts[seat]
        own = [mend for key, items in mends.items() if key[0] == seat for mend in items]
        used = [tokens(t, name) for t in tries]
        output = sum(o for _, o in used)
        share = f"{sum(t for t, _ in used) / output:.0%}" if output and any(isinstance(t.get("usageThoughtsTokens"), int) for t in tries) else "not recorded"
        costs = [t["costDollars"] for t in tries if isinstance(t.get("costDollars"), (int, float))]
        silent = sum(isinstance(t.get("costDollars"), str) for t in tries)
        at_most = "at most " if any(t.get("costIsAtMost") for t in tries) else ""
        cost = f"{at_most}{sum(costs):.2f}" + (f" and {silent} not reported" if silent else "") if costs or silent else "not recorded"
        print(f"| {name} | {len(drafts)} | {sum(checks[k] and not mends[k] for k in drafts)} | {sum(checks[k] for k in drafts)} | {len(own)} "
              f"| {sum(len(m.get('otherChanges') or []) for m in own)} | {sum(t.get('code') == 'ASSISTANT-RESPONSE-TRUNCATED' for t in tries)} "
              f"| {max((o for _, o in used), default=0):,} | {share} | {longest(tries, 'waitedSeconds')} | {longest(tries, 'firstTextSeconds')} | {cost} |")
    for (seat, stage), items in mends.items():
        for mend in items:
            for change in mend.get("otherChanges") or []:
                print(f"changed outside the fault: {model[seat]} ({stage}, mend {mend['mend']}): {change}")
    return 0 if not failed else 2 if by_choice else 1


def made(models=MODELS, run="cr-made", mode="native-source", without=None, skipped=False) -> dict:
    """A record that a run could leave: every model answers but `without`, which the person may have dropped."""
    seats = [{"seatId": f"seat-{i}", "modelId": name} for i, name in enumerate(models, 1)]
    facts = [{"kind": "model-answer", "stage": stage, "data": {"seat": seat["seatId"]}}
             for stage in STAGES for seat in seats if seat["modelId"] != without]
    facts += [{"kind": "model-answer", "stage": "converge", "data": {"seat": "seat-1"}},
              {"kind": "draft-assessment", "stage": "open", "data": {"seat": "seat-1", "certified": True}}]
    if skipped:
        facts.append({"kind": "seat-unavailable", "stage": "open",
                      "data": {"seat": f"seat-{models.index(without) + 1}", "code": SKIPPED}})
    return {"runId": run, "versions": {"mode": mode}, "seats": seats, "facts": facts}


def self_test() -> int:
    cases = [
        ("four models, all answer", made(), 0),
        ("two models", made(MODELS[:2]), 1),
        ("another fourth model", made((*MODELS[:3], "claude-opus-5-6")), 1),
        ("from numbers only", made(mode="structured-only"), 1),
        ("the first run", made(run=FIRST_RUN), 1),
        ("one model lost", made(without="grok-4.7"), 1),
        ("one model dropped by the person", made(without="grok-4.7", skipped=True), 2),
        ("dropped, and two models", made(MODELS[:2], without="gpt-6.3-astra", skipped=True), 1),
    ]
    wrong = 0
    for name, record, expected in cases:
        print(f"\n== {name}")
        got = judge(record)
        wrong += got != expected
        print(f"{'ok' if got == expected else 'WRONG'}: exit {got}, expected {expected}")
    print(f"\nself-test: {len(cases)} records, {wrong} wrong")
    return 1 if wrong else 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    sys.exit(self_test() if sys.argv[1] == "--self-test" else judge(json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))))
