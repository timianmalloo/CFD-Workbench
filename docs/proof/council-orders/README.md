---
id: proof-council-orders
title: "Council money: a cost is known only after the one written order of events"
type: proof-pack
summary: "Generated courses of replies, kills at any byte of the record, damaged ledger fields and silent models, on the code before and after the rule was turned round: 4,024 of 48,090 courses cost too little before, none after."
status: active
owner: "@a3c-council"
phase: validation
tags: [council, money, property-test, ledger]
links:
  - { to: adr-0020-compute-mediated-multi-model-rigor-council, rel: depends-on }
---

# Council money: the one written order of events

Before a request leaves, the most that it can cost is set aside. This note shows when that sum may go down to the counted cost.
The rule stands in ADR-0020 under "Money". The code is `LlmWire` and `LlmTally` in `src/CfdWorkbench.Core/Assistant/LlmWire.cs`.

## The accepted order of each format

`+` is one or more, `*` is any number. After the last event only the end of the connection may come.

| Format | Order |
|---|---|
| Anthropic | `message_start`, (`content_block_*` or `ping`)*, `message_delta` with `end_turn` or `max_tokens` and the counts, `ping`*, `message_stop` |
| OpenAI responses | `response.created`, (named parts of the output)*, `response.completed` or `response.incomplete` with the same status and the counts |
| Chat completions, xAI | (chunk with one choice)*, the chunk with `stop` or `length`, the counts in it or in a chunk without a choice behind it (if in both, with the same values), `[DONE]` |
| Gemini | (chunk with one candidate)*, the chunk with `STOP` or `MAX_TOKENS` and the counts |
| One JSON body | the same end words and counts in the body, and nothing but white space behind it |

## Result, 2027-01-01, arm64 (the laptop)

The stub counts honestly what it wrote so far. Each event that is not a count and not a mark is work that it bills. A course is any row of
up to three of 14 events, and each row that is one or two changes away from the usual answer of its provider, for five formats.

| Rule | Tried | Broken before (`0e212d5e8`) | Broken after |
|---|---|---|---|
| A course counts at least its true cost | 48,090 courses | 4,024 | 0 |
| A course never counts more than was set aside | 48,090 courses | 697 | 0 |
| Only a written order settles | 48,090 courses | 21,296 | 0 |
| Each written order settles | 48,090 courses | 0 | 0 |
| A kill at a byte of the record: the next start counts at least the true cost | 2,184 before, 1,825 after | 48 | 0 |
| The same kill: never above the amount of the person | the same | 0 | 0 |
| A damaged ledger field is refused, with the file and the line | 612 fields before, 720 after | 206 | 0 |
| A wait ends, or the person can drop it | 1,055 courses | 0 | 0 |
| Every model of three runs on one engine can be dropped | 8 models | 4, and both runs never ended | 0 |

The number of kills follows the length of the record: fewer requests fit into the amount when more of them count in full. Both numbers are of ten councils with a kill at
every 97th byte; the check in the suite keeps five councils and every 331st byte, for its time. The first run of the check for waits reported 16 courses
of xAI. That was a fault of the check: it took a foreign event for an end.

## Repeat it

```
CFD_TEST_ONLY=CouncilOrder_ tests/CfdWorkbench.Analysis.Tests/bin/Debug/net10.0/CfdWorkbench.Analysis.Tests.exe --harness
```

The lines `INFO CouncilOrder` hold the numbers.

## What this does not show

No raw stream of a live run is in the repository. The orders come from the pages of the providers, read on 2027-01-01, and from
hand-made transcripts. The page of xAI does not show its last chunks, and the page of Gemini shows no stream. If a real order is not in the table, the
person's count is too high and never too low. The report then says where the reply left the order (`orderLeftAt` of the attempt).
