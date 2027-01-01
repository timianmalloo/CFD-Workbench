---
mode: agent
description: Run live conformance evals against each installed coding harness and compare them with the last receipt, so a harness revision that breaks the pack's controls is found before work depends on it.
---
You are running the **harness-evals** workflow (`instrumentation-over-inference.instructions.md` IO1/IO5; `agent-coordination.instructions.md` CO12). Consume a compiled prompt when one is in hand (CO-S0). Find out whether each installed harness still honours the pack's controls by asking the harness, not by replaying recorded payloads.

1. **Status first** (no model call): `python3 docs/ai-forward-pack/scripts/harness-eval.py status`. If the question was only "is anything stale?", answer it and stop.
2. **Trust once per machine:** `harness-eval.py trust` creates the fixture folders and prints each host's step. Only the human grants trust; never add a bypass or approve-all flag.
3. **Self-test:** `harness-eval.py self-test` must be green. If a planted fault is missed, stop.
4. **Run:** `harness-eval.py run [--harness a,b] --record`. Two short sessions per harness, in parallel, on the account's own quota.
5. **Read each non-pass.** A `fail` names its cause from the evidence folder. An `inconclusive` is never a pass; say what would settle it. Repeat HE-01 or HE-06 once before calling it a regression.
6. **Route it:** a defect class, a dated payload fixture, and the channel set back to `observed-only` in the surface doc in the same change. Do not fix it here; hand off to `/investigate`.

The model's account of what it did is never evidence; verdicts come from files, hook records and the event stream. Receipts go to `docs/proof/harness-evals/`. Show the result table, failures first, and append the audit entry (AL5).

${input}
