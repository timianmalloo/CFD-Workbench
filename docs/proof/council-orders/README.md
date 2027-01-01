---
id: proof-council-orders
title: "Council money: a cost is known only after the one written order of events"
type: proof-pack
summary: "Generated courses of replies, kills at any byte of the record, damaged ledger fields and silent models, on the code before and after the rule was turned round: the whole disk-full council held $49.84 of $30 before, never more than $30 after."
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
| Chat completions, xAI | (chunk with one choice)*, the chunk with `stop` or `length`, the counts once, in it or in a chunk without a choice behind it, `[DONE]` |
| Gemini | (chunk with one candidate)*, the chunk with `STOP` or `MAX_TOKENS` and the counts |
| One JSON body | the same end words and counts in the body, and nothing but white space behind it |

An event has one name, made from the line `event:`, its data and the format of the request. If these do not agree, if the event holds an
error, or if it holds a part of another format, it is in no order. The counts stand in one place of each format. A second usage anywhere in the
event with other values is out of order.

## What is set aside for the output

| Model | Limit sent | Does the limit count the reasoning? | Set aside before (`8110020e4`) | Now |
|---|---|---|---|---|
| claude-fable-5-2 | 128,000 | yes | $5.12 | $5.12 |
| claude-opus-5-6, claude-opus-5-5 | 128,000 | yes | $2.56 | $2.56 |
| gpt-6.3-astra | 128,000 | yes | $5.12 | $5.12 |
| gemini-4-carbon | 65,536 | yes | $1.31 | $1.31 |
| grok-4.7, first try | none, so 128,000 visible | no: reasoning comes on top | $3.00 | $3.77 |
| grok-4.7, after a cut reply | 256,000 visible | no: reasoning comes on top | $1.54 | $4.54 |

The input comes on top. From a prompt of 200,000 tokens on, the price of grok-4.7 is double. The sentence of each provider stands beside
its row in `CouncilModelTable`, with the address and the day. No page bounds the reasoning of grok-4.7, so its whole context window of
500,000 tokens is set aside for that alone.

## Result, 2027-01-01, arm64 (the laptop)

The judge is written by hand from the pages of the providers: its order, its prices and its limits come from there and not from the product. The stub
counts honestly what it wrote so far, and stops at the limit where its provider would. Its cost is not cut to what was set aside. A course
is any row of up to three of 17 events, and each row that is one or two changes away from the usual answer of its provider, for five formats, xAI
with both of its limits.

| Rule | Tried | Broken before (`8110020e4`) | Broken after |
|---|---|---|---|
| A course counts at least its true cost | 96,370 courses | 45 | 0 |
| A course never counts more than was set aside | 96,370 courses | 0 | 0 |
| Only a written order settles | 96,370 courses | 360 | 0 |
| Each written order settles | 96,370 courses | 0 | 0 |
| A reply of another format settles nothing | 41 replies | 7 | 0 |
| The sum set aside covers the worst reading of the page | 6 limits | 2 | 0 |
| A settled row without the counts that give it is refused | 6 rows | 6 | 0 |
| Two large counts of an old row add up | 2 rows | 2, below zero | 0 |
| The disk refuses outcomes: run and record agree, and stay in the amount | 4 councils | 3, one with $49.84 of $30 | 0 |
| A kill at a byte of the record: the next start counts at least the true cost | 417 before, 348 after | 0 | 0 |
| A damaged ledger field is refused, with the file and the line | 720 fields | 10 | 0 |
| A wait ends, or the person can drop it | 1,535 courses | 0 | 0 |

The number of kills follows the length of the record. An earlier edition of this note compared `0e212d5e8` with `8110020e4`, with a
judge that took its prices and its ceiling from the product.

## Repeat it

```
CFD_TEST_ONLY=CouncilOrder_ tests/CfdWorkbench.Analysis.Tests/bin/Debug/net10.0/CfdWorkbench.Analysis.Tests.exe --harness
```

The lines `INFO CouncilOrder` hold the numbers.

## What this does not show

No raw stream of a live run is in the repository. The orders come from the pages of the providers, read on 2027-01-01, and from
hand-made transcripts. The page of xAI does not show its last chunks, and the page of Gemini shows no stream. If a real order is not in the table, the
person's count is too high and never too low. If xAI repeats its counts behind the end word, each of its requests counts in full. The report then says where the reply left the order (`orderLeftAt` of the attempt).

A reservation row whose amount was changed to another valid number is not found: it holds nothing that proves it. After the disk
refused an outcome, Workbench does not write it again later, so that request counts in full for good. A changed list price must
keep the old one in the table, or the rows from before that day are refused.
