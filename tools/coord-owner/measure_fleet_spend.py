#!/usr/bin/env python3
"""measure_fleet_spend.py - one spend table for a cross-harness fleet: tokens and tool calls by agent and by model.

Reads, from disk only (FR-051 - a cold session rebuilds spend without a scratchpad):
  --xharness-dir   xharness_runner.py output: <track>.meta.json beside its <track>.<harness>.jsonl
  --transcripts-dir  any other *.jsonl / *.json transcript (AGY swarm logs, hand-saved CLI output);
                   the agent is the file stem
Formats, detected per line:
  Claude stream-json / json  `assistant` rows (message.usage, message.model, tool_use blocks, deduped by id)
                             and the closing `result` row (usage, modelUsage, total_cost_usd), which wins
  Codex exec --json          `turn.completed` usage; `item.completed` items of a tool type count as calls
  Grok json, AGY jsonl       any row with `usage` (input/prompt, output/completion aliases) and
                             `tool_calls` lists or tool-typed rows
Token fields are normalised: `input` is uncached input (Codex's cached_input_tokens is moved to
`cache_read`, since Codex counts it inside input_tokens). A source with no usage row reports
tokens as null - "not recorded", never 0.

USAGE
  python tools/coord-owner/measure_fleet_spend.py --xharness-dir <dir> [--transcripts-dir <dir>] [--json | --markdown]
  python tools/coord-owner/measure_fleet_spend.py --self-test

EXIT  0 ok · 2 usage (no readable directory given)
"""

import argparse
import json
import sys
import tempfile
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

TOKEN_FIELDS = ("input", "output", "cache_read", "cache_write")
CODEX_TOOL_ITEMS = {"command_execution", "mcp_tool_call", "file_change", "web_search", "function_call"}
GENERIC_TOOL_TYPES = {"tool_call", "tool_use", "function_call", "tool"}
# assume: Grok json and AGY transcript rows carry `usage` with OpenAI-style or Anthropic-style keys and
# list tool calls in `tool_calls` or as tool-typed rows; confirmed when a captured transcript parses with
# non-null tokens; if false, those sources report tokens null ("not recorded") rather than a wrong number.
ALIASES = {
    "input": ("input_tokens", "prompt_tokens", "inputTokens"),
    "output": ("output_tokens", "completion_tokens", "outputTokens"),
    "cache_read": ("cache_read_input_tokens", "cacheReadInputTokens", "cached_tokens"),
    "cache_write": ("cache_creation_input_tokens", "cacheCreationInputTokens"),
}


def tokens_of(usage):
    out = {}
    for field, keys in ALIASES.items():
        out[field] = next((int(usage[k]) for k in keys if isinstance(usage.get(k), (int, float))), 0)
    return out


def add(total, part):
    for field in TOKEN_FIELDS:
        total[field] = total.get(field, 0) + part.get(field, 0)
    return total


class Source:
    """One transcript's spend."""

    def __init__(self, agent, harness=None, model=None):
        self.agent, self.harness, self.default_model = agent, harness, model or "unknown"
        self.assistant = {}            # Claude message id -> (model, tokens)
        self.result = None             # Claude closing result tokens
        self.result_models = {}        # Claude modelUsage model -> tokens
        self.generic = {}              # model -> tokens (Codex, Grok, AGY)
        self.tool_ids, self.tool_calls = set(), 0
        self.cost_usd, self.unparsed = None, 0

    def feed(self, row):
        kind = row.get("type")
        if kind == "assistant" and isinstance(row.get("message"), dict):
            message = row["message"]
            for block in message.get("content") or []:
                if isinstance(block, dict) and block.get("type") == "tool_use":
                    self.tool_ids.add(block.get("id") or id(block))
            if isinstance(message.get("usage"), dict):
                self.assistant[message.get("id") or len(self.assistant)] = (
                    message.get("model") or self.default_model, tokens_of(message["usage"]))
            return
        if kind == "result" and isinstance(row.get("usage"), dict):
            self.result = tokens_of(row["usage"])
            if isinstance(row.get("total_cost_usd"), (int, float)):
                self.cost_usd = float(row["total_cost_usd"])
            for model, usage in (row.get("modelUsage") or {}).items():
                if isinstance(usage, dict):
                    self.result_models[model] = tokens_of(usage)
            return
        if kind == "turn.completed" and isinstance(row.get("usage"), dict):
            part = tokens_of(row["usage"])
            cached = int(row["usage"].get("cached_input_tokens") or 0)
            part["input"] = max(part["input"] - cached, 0)
            part["cache_read"] += cached
            add(self.generic.setdefault(self.default_model, {}), part)
            return
        if kind == "item.completed" and isinstance(row.get("item"), dict):
            if row["item"].get("type") in CODEX_TOOL_ITEMS:
                self.tool_calls += 1
            return
        matched = False
        if isinstance(row.get("usage"), dict):
            add(self.generic.setdefault(row.get("model") or self.default_model, {}), tokens_of(row["usage"]))
            matched = True
        if isinstance(row.get("tool_calls"), list):
            self.tool_calls += len(row["tool_calls"])
            matched = True
        elif kind in GENERIC_TOOL_TYPES:
            self.tool_calls += 1
            matched = True
        if not matched and kind not in ("system", "user", "thread.started", "turn.started", "item.started"):
            self.unparsed += 1

    def by_model(self):
        """model -> tokens; the Claude result row wins over the per-message sum."""
        models = {}
        if self.result_models:
            models.update({m: dict(t) for m, t in self.result_models.items()})
        elif self.result is not None:
            model = next((m for m, _ in self.assistant.values() if m), self.default_model)
            models[model] = dict(self.result)
        else:
            for model, part in self.assistant.values():
                add(models.setdefault(model, {}), part)
        for model, part in self.generic.items():
            add(models.setdefault(model, {}), part)
        return models

    def summary(self):
        models = self.by_model()
        tokens = None
        if models:
            tokens = {}
            for part in models.values():
                add(tokens, part)
        return {"agent": self.agent, "harness": self.harness, "models": sorted(str(m) for m in models),
                "tokens": tokens, "tool_calls": self.tool_calls + len(self.tool_ids),
                "cost_usd": self.cost_usd, "unparsed_rows": self.unparsed}


def read_rows(path):
    text = Path(path).read_text(encoding="utf-8", errors="replace")
    stripped = text.strip()
    if stripped.startswith("{") and "\n{" not in stripped:
        try:
            yield json.loads(stripped)
            return
        except json.JSONDecodeError:
            pass
    for line in text.splitlines():
        line = line.strip()
        if not line:
            continue
        try:
            row = json.loads(line)
        except json.JSONDecodeError:
            continue
        if isinstance(row, dict):
            yield row


def load_source(path, agent, harness=None, model=None):
    source = Source(agent, harness, model)
    for row in read_rows(path):
        source.feed(row)
    return source


def collect(xharness_dir=None, transcripts_dir=None):
    sources, seen = [], set()
    if xharness_dir:
        for meta_path in sorted(Path(xharness_dir).glob("*.meta.json")):
            meta = json.loads(meta_path.read_text(encoding="utf-8"))
            out = Path(xharness_dir) / meta.get("stdout_file", "")
            seen.add(out.resolve())
            if not out.is_file():
                sources.append(Source(meta.get("track") or meta_path.stem, meta.get("harness"), meta.get("model")))
                continue
            sources.append(load_source(out, meta.get("track") or meta_path.stem, meta.get("harness"), meta.get("model")))
    if transcripts_dir:
        for path in sorted(Path(transcripts_dir).rglob("*")):
            if path.suffix in (".jsonl", ".json") and not path.name.endswith(".meta.json") and path.resolve() not in seen:
                sources.append(load_source(path, path.stem))
    return sources


def aggregate(sources):
    agents = [s.summary() for s in sources]
    models = {}
    for source in sources:
        for model, part in source.by_model().items():
            row = models.setdefault(str(model), {"model": str(model), "agents": 0, "tokens": {}})
            row["agents"] += 1
            add(row["tokens"], part)
    totals = {"tokens": {}, "tool_calls": sum(a["tool_calls"] for a in agents),
              "cost_usd": round(sum(a["cost_usd"] for a in agents if a["cost_usd"] is not None), 6),
              "agents_not_recorded": sum(1 for a in agents if a["tokens"] is None)}
    for row in agents:
        if row["tokens"]:
            add(totals["tokens"], row["tokens"])
    return {"by_agent": agents, "by_model": sorted(models.values(), key=lambda r: r["model"]), "totals": totals}


def markdown(report):
    def cells(tokens):
        return ["not recorded"] * 4 if tokens is None else [str(tokens.get(f, 0)) for f in TOKEN_FIELDS]
    lines = ["| agent | harness | models | input | output | cache read | cache write | tool calls |",
             "|---|---|---|---|---|---|---|---|"]
    for row in report["by_agent"]:
        lines.append("| " + " | ".join([row["agent"], row["harness"] or "-", ", ".join(row["models"]) or "-",
                                        *cells(row["tokens"]), str(row["tool_calls"])]) + " |")
    lines += ["", "| model | agents | input | output | cache read | cache write |", "|---|---|---|---|---|---|"]
    for row in report["by_model"]:
        lines.append("| " + " | ".join([row["model"], str(row["agents"]), *cells(row["tokens"])]) + " |")
    return "\n".join(lines)


def self_test():
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        claude = [
            {"type": "system", "subtype": "init"},
            {"type": "assistant", "message": {"id": "m1", "model": "claude-opus-5-5",
                                              "usage": {"input_tokens": 10, "output_tokens": 5},
                                              "content": [{"type": "tool_use", "id": "t1"}]}},
            {"type": "assistant", "message": {"id": "m1", "model": "claude-opus-5-5",
                                              "usage": {"input_tokens": 10, "output_tokens": 5},
                                              "content": [{"type": "tool_use", "id": "t1"}]}},
            {"type": "result", "total_cost_usd": 0.5,
             "usage": {"input_tokens": 100, "output_tokens": 40, "cache_read_input_tokens": 7}},
        ]
        codex = [{"type": "thread.started"},
                 {"type": "item.completed", "item": {"type": "command_execution"}},
                 {"type": "item.completed", "item": {"type": "agent_message"}},
                 {"type": "turn.completed", "usage": {"input_tokens": 50, "cached_input_tokens": 20, "output_tokens": 9}}]
        for name, rows in (("a.claude-cli.jsonl", claude), ("b.codex-cli.jsonl", codex)):
            with open(root / name, "w", encoding="utf-8", newline="\n") as handle:
                handle.write("\n".join(json.dumps(r) for r in rows) + "\n")
        for track, harness, model in (("a", "claude-cli", "claude-opus-5-5"), ("b", "codex-cli", "gpt-6.3-astra"),
                                      ("c", "grok-cli", "grok-4.7")):
            with open(root / "{}.meta.json".format(track), "w", encoding="utf-8", newline="\n") as handle:
                json.dump({"track": track, "harness": harness, "model": model,
                           "stdout_file": "{}.{}.jsonl".format(track, harness)}, handle)
        report = aggregate(collect(root))
        agents = {row["agent"]: row for row in report["by_agent"]}
        assert agents["a"]["tokens"] == {"input": 100, "output": 40, "cache_read": 7, "cache_write": 0}, agents["a"]
        assert agents["a"]["tool_calls"] == 1, "a repeated tool_use id counts once"
        assert agents["b"]["tokens"] == {"input": 30, "output": 9, "cache_read": 20, "cache_write": 0}, agents["b"]
        assert agents["b"]["tool_calls"] == 1
        assert agents["c"]["tokens"] is None, "a missing transcript is not recorded, never 0"
        assert report["totals"]["agents_not_recorded"] == 1 and report["totals"]["tool_calls"] == 2
        assert [r["model"] for r in report["by_model"]] == ["claude-opus-5-5", "gpt-6.3-astra"]
        assert "not recorded" in markdown(report)
    print("measure_fleet_spend self-test OK")
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--xharness-dir")
    p.add_argument("--transcripts-dir")
    p.add_argument("--json", action="store_true")
    p.add_argument("--markdown", action="store_true")
    p.add_argument("--self-test", action="store_true")
    args = p.parse_args(argv)
    if args.self_test:
        return self_test()
    dirs = [d for d in (args.xharness_dir, args.transcripts_dir) if d]
    if not dirs or not all(Path(d).is_dir() for d in dirs):
        print("measure_fleet_spend: give --xharness-dir and/or --transcripts-dir as existing directories", file=sys.stderr)
        return 2
    report = aggregate(collect(args.xharness_dir, args.transcripts_dir))
    print(markdown(report) if args.markdown and not args.json else json.dumps(report, indent=2, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main())
