#!/usr/bin/env python3
"""Messages between the two laptops' sessions, carried by git.

`.agents/mail/` and `.agents/requests.jsonl` are git-ignored, so nothing the coord tools write reaches the other
laptop. This register does: `docs/coordination/xmsg.jsonl`, one JSON object per line, append-only, union-merged by the
`coord-register` merge driver. Any harness runs it as a plain command (Claude Code, Codex, Copilot CLI, Grok,
Antigravity, Git Bash, PowerShell, WSL).

Machines are roles, never host names: arm64, x64-gpu. The repository is public: text that looks like a secret is refused.

  post   --from M --to M|both --kind KIND --text TEXT [--ref REF]
  unread --as M [--mark]    messages to M (or both) from the other machine that M has not marked read
  list   [--last N]
  check                     the file parses, ids are unique, kinds and machines are known, no secret-looking text

Two kinds of line, both appended, never edited: a message {"id","at","from","to","kind","text"[,"ref"]} and a read mark
{"read","by","at"} (one per machine per message). Message ids are time + machine + random, so two laptops posting at once
cannot collide. Read marks are separate lines, so the two laptops never rewrite one field. After `unread --mark`, commit
the register so the mark travels. --from / --as default to the CFD_MACHINE environment variable.
"""

import argparse
import json
import os
import re
import secrets
import sys
from datetime import datetime, timezone
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
REGISTER = ROOT / "docs" / "coordination" / "xmsg.jsonl"
MACHINES = ("arm64", "x64-gpu")
KINDS = ("handoff", "ready", "review", "decision-request", "ruling", "blocked", "done", "note")
SECRET_PATTERNS = (
    re.compile(r"gh[pousr]_[A-Za-z0-9]{20,}"),
    re.compile(r"github_pat_[A-Za-z0-9_]{20,}"),
    re.compile(r"\bsk-[A-Za-z0-9_-]{20,}"),
    re.compile(r"\bAKIA[0-9A-Z]{16}\b"),
    re.compile(r"\bxox[abprs]-[A-Za-z0-9-]{10,}"),
    re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----"),
    re.compile(r"(?i)\b(?:password|passwd|secret|api[_-]?key|token)\s*[=:]\s*\S{8,}"),
    re.compile(r"(?i)\bbearer\s+[A-Za-z0-9._~+/=-]{20,}"),
)


def looks_secret(text):
    return any(pattern.search(text) for pattern in SECRET_PATTERNS)


def machine(name, role):
    name = name or os.environ.get("CFD_MACHINE")
    if name not in MACHINES:
        raise SystemExit("xmsg: {} must be one of {} (or set CFD_MACHINE), not {!r}".format(role, ", ".join(MACHINES), name))
    return name


def parse(register):
    """Return (rows, problems). A torn last line (no newline, not JSON) is a problem but never stops the read."""
    if not register.exists():
        return [], []
    lines = register.read_bytes().decode("utf-8", errors="replace").split("\n")
    rows, problems = [], []
    for number, line in enumerate(lines, 1):
        if not line.strip():
            continue
        try:
            row = json.loads(line)
            if not isinstance(row, dict):
                raise ValueError("not an object")
        except ValueError as exc:
            problems.append("line {} is not a JSON object ({})".format(number, exc))
            continue
        rows.append(row)
    return rows, problems


def split(rows):
    messages = [row for row in rows if "id" in row]
    reads = [row for row in rows if "read" in row]
    return sorted(messages, key=lambda row: str(row.get("at", ""))), reads


def append(register, row):
    register.parent.mkdir(parents=True, exist_ok=True)
    tail_open = False
    if register.exists() and register.stat().st_size:
        with register.open("rb") as handle:
            handle.seek(-1, os.SEEK_END)
            tail_open = handle.read(1) != b"\n"
    with register.open("a", encoding="utf-8", newline="\n") as handle:
        handle.write(("\n" if tail_open else "") + json.dumps(row, ensure_ascii=False) + "\n")


def now():
    return datetime.now(timezone.utc)


def post(register, sender, to, kind, text, ref=None):
    if kind not in KINDS:
        raise SystemExit("xmsg: kind must be one of " + ", ".join(KINDS))
    if to not in MACHINES + ("both",):
        raise SystemExit("xmsg: --to must be one of " + ", ".join(MACHINES + ("both",)))
    if looks_secret(text) or (ref and looks_secret(ref)):
        raise SystemExit("xmsg: refused: the text looks like a secret, and this repository is public")
    stamp = now()
    row = {"id": "{}-{}-{}".format(stamp.strftime("%Y%m%dT%H%M%SZ"), sender, secrets.token_hex(4)),
           "at": stamp.strftime("%Y-%m-%dT%H:%M:%SZ"), "from": sender, "to": to, "kind": kind, "text": text}
    if ref:
        row["ref"] = ref
    append(register, row)
    return row


def unread(register, me):
    rows, _ = parse(register)
    messages, reads = split(rows)
    seen = {row["read"] for row in reads if row.get("by") == me}
    return [row for row in messages if row.get("to") in (me, "both") and row.get("from") != me and row["id"] not in seen]


def mark(register, me, messages):
    stamp = now().strftime("%Y-%m-%dT%H:%M:%SZ")
    for row in messages:
        append(register, {"read": row["id"], "by": me, "at": stamp})


def show(messages):
    for row in messages:
        ref = " [" + row["ref"] + "]" if row.get("ref") else ""
        print("{} {} {}->{} {}{}: {}".format(row["id"], row["at"], row["from"], row["to"], row["kind"], ref, row["text"]))


def check(register):
    rows, problems = parse(register)
    messages, reads = split(rows)
    seen = set()
    for row in messages:
        for key in ("at", "from", "to", "kind", "text"):
            if not isinstance(row.get(key), str):
                problems.append("{}: missing text field {!r}".format(row["id"], key))
        if row["id"] in seen:
            problems.append("{}: duplicate id".format(row["id"]))
        seen.add(row["id"])
        if row.get("kind") not in KINDS:
            problems.append("{}: unknown kind {!r}".format(row["id"], row.get("kind")))
        if row.get("from") not in MACHINES or row.get("to") not in MACHINES + ("both",):
            problems.append("{}: unknown machine in from/to".format(row["id"]))
        if looks_secret(str(row.get("text", "")) + " " + str(row.get("ref", ""))):
            problems.append("{}: text looks like a secret".format(row["id"]))
    for row in reads:
        if row["read"] not in seen:
            problems.append("read mark for unknown message {!r}".format(row["read"]))
        if row.get("by") not in MACHINES:
            problems.append("read mark {!r}: unknown machine".format(row["read"]))
    for problem in problems:
        print("xmsg check: " + problem)
    if not problems:
        print("xmsg check: ok ({} messages, {} read marks)".format(len(messages), len(reads)))
    return 1 if problems else 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--register", default=str(REGISTER))
    commands = parser.add_subparsers(dest="command")
    posting = commands.add_parser("post")
    posting.add_argument("--from", dest="sender")
    posting.add_argument("--to", required=True)
    posting.add_argument("--kind", required=True)
    posting.add_argument("--text", required=True)
    posting.add_argument("--ref")
    reading = commands.add_parser("unread")
    reading.add_argument("--as", dest="me")
    reading.add_argument("--mark", action="store_true")
    listing = commands.add_parser("list")
    listing.add_argument("--last", type=int, default=20)
    commands.add_parser("check")
    args = parser.parse_args(argv)
    register = Path(args.register)
    if args.command == "post":
        row = post(register, machine(args.sender, "--from"), args.to, args.kind, args.text, args.ref)
        show([row])
        print("now commit docs/coordination/xmsg.jsonl and push")
    elif args.command == "unread":
        me = machine(args.me, "--as")
        rows = unread(register, me)
        show(rows)
        print("{} unread for {}".format(len(rows), me))
        if args.mark and rows:
            mark(register, me, rows)
            print("marked read; commit docs/coordination/xmsg.jsonl and push so the mark travels")
    elif args.command == "list":
        show(split(parse(register)[0])[0][-args.last:])
    elif args.command == "check":
        return check(register)
    else:
        parser.print_help()
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
