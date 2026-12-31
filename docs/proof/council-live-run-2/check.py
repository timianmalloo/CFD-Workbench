"""Applies the pass rule of the second live council run to a stored report. Usage: check.py <council.json>. Exit 0 pass, 1 fail.

The rule was written before the run (README.md). This program reads the report only; it sends nothing.
"""
import json
import sys
from collections import defaultdict
from pathlib import Path

STAGES = ("open", "collaborate", "disconfirm")


def main() -> int:
    report = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
    model = {seat["seatId"]: seat["modelId"] for seat in report["seats"]}
    answers, checks, mends, attempts = set(), {}, defaultdict(list), defaultdict(list)
    for fact in report["facts"]:
        data, stage = fact["data"], fact["stage"]
        key = (data.get("seat"), stage)
        if fact["kind"] == "model-answer":
            answers.add(key)
        elif fact["kind"] == "draft-assessment":
            checks[key] = bool(data["certified"])
        elif fact["kind"] == "draft-mend":
            mends[key].append(data)
        elif fact["kind"] == "attempt":
            attempts[data.get("seat")].append(data)

    missing = [f"{model[seat]} ({stage})" for seat in model for stage in STAGES if (seat, stage) not in answers]
    closing = [model[seat] for seat, stage in answers if stage == "converge"]
    after = sum(checks.values())
    rules = [
        ("every model answers in the three rounds", not missing, "missing: " + ", ".join(missing) if missing else "none missing"),
        ("at least one certified draft", after >= 1, f"{after} of {len(checks)}"),
        ("one closing answer", len(closing) == 1, ", ".join(closing) or "none"),
    ]
    for name, passed, detail in rules:
        print(f"{'PASS' if passed else 'FAIL'}  {name}: {detail}")

    print("\n| Model | Drafts | Certified before a mend | Certified after | Mends | Cut replies | Longest output | Cost (dollars) |")
    print("|---|---|---|---|---|---|---|---|")
    for seat, name in model.items():
        drafts = [key for key in checks if key[0] == seat]
        first = sum(1 for key in drafts if checks[key] and not mends[key])
        tries = attempts[seat]
        cut = sum(1 for t in tries if t.get("code") == "ASSISTANT-RESPONSE-TRUNCATED")
        beside = any(word in name for word in ("grok", "gemini"))  # these two report the thinking beside the answer

        def tokens(attempt: dict) -> int:
            parts = [attempt.get("usageOutputTokens")] + ([attempt.get("usageThoughtsTokens")] if beside else [])
            return sum(p for p in parts if isinstance(p, int))

        costs = [t["costDollars"] for t in tries if isinstance(t.get("costDollars"), (int, float))]
        silent = len([t for t in tries if isinstance(t.get("costDollars"), str)])
        cost = (f"{sum(costs):.2f}" + (f" and {silent} not reported" if silent else "")) if costs or silent else "not recorded"
        print(f"| {name} | {len(drafts)} | {first} | {sum(checks[key] for key in drafts)} | {sum(len(mends[key]) for key in drafts)} "
              f"| {cut} | {max(map(tokens, tries), default=0):,} | {cost} |")
    return 0 if all(passed for _, passed, _ in rules) else 1


if __name__ == "__main__":
    sys.exit(main())
