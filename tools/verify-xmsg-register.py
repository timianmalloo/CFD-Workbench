#!/usr/bin/env python3
"""REGISTER-SHAPE-AT-PUSH: verify xmsg rows before a malformed merge reaches a join."""
import argparse
from pathlib import Path
import sys
import tempfile

import xmsg


def check(register: Path) -> int:
    # xmsg.split classifies by key presence. A row can otherwise belong to
    # both groups or neither, and read marks can silently gain merge fields.
    if not register.is_file():
        print("xmsg check: missing register")
        return 1
    rows, problems = xmsg.parse(register)
    if problems:
        print(f"xmsg check: {problems[0]}")
        return 1
    for number, row in enumerate(rows, 1):
        if "read" in row:
            if set(row) != {"read", "by", "at"} or not all(isinstance(v, str) and v for v in row.values()):
                print(f"xmsg check: row {number} must contain only read, by and at as nonempty strings")
                return 1
        elif not isinstance(row.get("id"), str) or not row["id"]:
            print(f"xmsg check: row {number} needs a message id or a read mark")
            return 1
    return xmsg.check(register)


def self_test() -> int:
    with tempfile.TemporaryDirectory() as directory:
        register = Path(directory) / "xmsg.jsonl"
        message = xmsg.post(register, "arm64", "x64-gpu", "note", "fixture")
        xmsg.mark(register, "x64-gpu", [message])
        if check(register) != 0:
            return 1
        clean = register.read_bytes()
        for field in ("id", "renumbered_from"):
            register.write_bytes(clean)
            xmsg.append(register, {"read": message["id"], "by": "arm64", "at": message["at"], field: "synthetic"})
            if check(register) != 1:
                print(f"xmsg self-test: accepted a read mark with {field}")
                return 1
    print("xmsg self-test: clean register passed and synthetic read fields failed")
    return 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--register", type=Path, default=xmsg.REGISTER)
    args = parser.parse_args()
    sys.exit(self_test() if args.self_test else check(args.register))
