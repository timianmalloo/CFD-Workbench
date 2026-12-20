#!/usr/bin/env python3
"""xharness_runner.py - launch one track's worker on a local CLI harness, with FR-073 caps and a metadata record.

One run = one worker = one brief, in one worktree. The runner:
  * resolves the harness binary from CLAUDE_BIN / CODEX_BIN / GROK_BIN, else `shutil.which`,
  * builds the headless command for the harness (table HARNESSES below),
  * sets the FR-073 solver-coexistence caps in the child's environment
    (DOTNET_PROCESSOR_COUNT=2, DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1, MSBUILDDISABLENODEREUSE=1),
  * streams the worker's stdout to <out-dir>/<track>.<harness>.jsonl and stderr to .stderr.txt,
  * writes <out-dir>/<track>.meta.json: track, harness, model, effort, worktree, command,
    status (ok | failed | timeout | harness-missing | dry-run), returncode, duration_seconds,
    started_at, output files. The record is written on every path, a failure included, so
    measure_fleet_spend.py and a cold resume read it from disk (FR-051).

The brief is passed on stdin where the harness reads it there (claude, codex), and with
`--prompt-file` for grok. The worktree is the child's cwd and the harness's own cwd flag.

USAGE
  python tools/coord-owner/xharness_runner.py --track t24 --harness claude-cli --model claude-opus-5-5 \\
      --effort high --worktree <path> --brief-file <brief.md> --out-dir <dir> [--dry-run] [--timeout-seconds N]
  python tools/coord-owner/xharness_runner.py --self-test

EXIT  the worker's return code · 0 on --dry-run · 2 usage · 4 harness binary not found · 124 timeout
"""

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
from datetime import datetime, timezone
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

FR073_ENV = {
    "DOTNET_PROCESSOR_COUNT": "2",
    "DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER": "1",
    "MSBUILDDISABLENODEREUSE": "1",
}
# Flags verified against each CLI's --help on 2026-12-20 (claude 2.1.353, codex 0.179.0, grok 1.0.116).
HARNESSES = {
    "claude-cli": {"env": "CLAUDE_BIN", "binary": "claude", "stdin": True},
    "codex-cli": {"env": "CODEX_BIN", "binary": "codex", "stdin": True},
    "grok-cli": {"env": "GROK_BIN", "binary": "grok", "stdin": False},
}


def resolve_binary(harness, environ=None):
    environ = os.environ if environ is None else environ
    spec = HARNESSES[harness]
    override = environ.get(spec["env"])
    if override:
        return override if Path(override).is_file() or shutil.which(override) else None
    return shutil.which(spec["binary"])


def build_command(harness, binary, model, effort, worktree, brief_file):
    """argv for one headless run. Pure: touches neither the filesystem nor the clock."""
    if harness == "claude-cli":
        cmd = [binary, "-p", "--output-format", "stream-json", "--verbose"]
        cmd += ["--model", model] if model else []
        cmd += ["--effort", effort] if effort else []
        return cmd
    if harness == "codex-cli":
        cmd = [binary, "exec", "--json", "-C", str(worktree)]
        cmd += ["-m", model] if model else []
        cmd += ["-c", "model_reasoning_effort={}".format(effort)] if effort else []
        return cmd + ["-"]
    if harness == "grok-cli":
        cmd = [binary, "--prompt-file", str(brief_file), "--output-format", "json", "--cwd", str(worktree)]
        cmd += ["-m", model] if model else []
        cmd += ["--reasoning-effort", effort] if effort else []
        return cmd
    raise ValueError("unknown harness {!r}".format(harness))


def child_env(base=None):
    env = dict(os.environ if base is None else base)
    env.update(FR073_ENV)
    return env


def write_json(path, record):
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(record, handle, indent=2, sort_keys=True)
        handle.write("\n")


def launch(args, environ=None, quiet=False):
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    stdout_path = out_dir / "{}.{}.jsonl".format(args.track, args.harness)
    stderr_path = out_dir / "{}.{}.stderr.txt".format(args.track, args.harness)
    meta_path = out_dir / "{}.meta.json".format(args.track)
    binary = resolve_binary(args.harness, environ)
    record = {
        "track": args.track, "harness": args.harness, "model": args.model, "effort": args.effort,
        "worktree": str(args.worktree), "brief_file": str(args.brief_file),
        "env_caps": FR073_ENV, "stdout_file": stdout_path.name, "stderr_file": stderr_path.name,
        "started_at": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "returncode": None, "duration_seconds": None,
    }
    command = build_command(args.harness, binary or HARNESSES[args.harness]["binary"], args.model,
                            args.effort, args.worktree, args.brief_file)
    record["command"] = command
    if args.dry_run:
        record["status"] = "dry-run"
        write_json(meta_path, record)
        if not quiet:
            print(json.dumps(record, indent=2, sort_keys=True))
        return 0
    if binary is None:
        record["status"] = "harness-missing"
        write_json(meta_path, record)
        print("xharness_runner: {} not found (set {} or put {} on PATH)".format(
            args.harness, HARNESSES[args.harness]["env"], HARNESSES[args.harness]["binary"]), file=sys.stderr)
        return 4
    brief = Path(args.brief_file).read_text(encoding="utf-8")
    started = time.monotonic()
    with open(stdout_path, "w", encoding="utf-8", newline="\n") as out, \
            open(stderr_path, "w", encoding="utf-8", newline="\n") as err:
        try:
            done = subprocess.run(command, cwd=str(args.worktree), env=child_env(environ),
                                  input=brief if HARNESSES[args.harness]["stdin"] else None,
                                  stdout=out, stderr=err, text=True, encoding="utf-8", errors="replace",
                                  timeout=args.timeout_seconds)
            record["returncode"] = done.returncode
            record["status"] = "ok" if done.returncode == 0 else "failed"
        except subprocess.TimeoutExpired:
            record["returncode"] = 124
            record["status"] = "timeout"
        except OSError as exc:
            record["returncode"] = 4
            record["status"] = "harness-missing"
            err.write(str(exc) + "\n")
    record["duration_seconds"] = round(time.monotonic() - started, 3)
    write_json(meta_path, record)
    print("xharness_runner: {} {} status={} rc={} {:.1f}s -> {}".format(
        args.track, args.harness, record["status"], record["returncode"], record["duration_seconds"], meta_path.name))
    return record["returncode"]


def parser():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--track")
    p.add_argument("--harness", choices=sorted(HARNESSES))
    p.add_argument("--model")
    p.add_argument("--effort")
    p.add_argument("--worktree")
    p.add_argument("--brief-file")
    p.add_argument("--out-dir")
    p.add_argument("--timeout-seconds", type=float, default=7200.0)
    p.add_argument("--dry-run", action="store_true")
    p.add_argument("--self-test", action="store_true")
    return p


def self_test():
    claude = build_command("claude-cli", "claude", "claude-opus-5-5", "high", "wt", "b.md")
    assert claude[:4] == ["claude", "-p", "--output-format", "stream-json"] and "--effort" in claude
    codex = build_command("codex-cli", "codex", "gpt-6.3-astra", "high", "wt", "b.md")
    assert codex[:5] == ["codex", "exec", "--json", "-C", "wt"] and codex[-1] == "-"
    assert "model_reasoning_effort=high" in codex
    grok = build_command("grok-cli", "grok", "grok-4.7", "xhigh", "wt", "b.md")
    assert grok[1:3] == ["--prompt-file", "b.md"] and "--cwd" in grok
    env = child_env({"DOTNET_PROCESSOR_COUNT": "16", "PATH": "x"})
    assert env["DOTNET_PROCESSOR_COUNT"] == "2" and env["MSBUILDDISABLENODEREUSE"] == "1" and env["PATH"] == "x"
    assert resolve_binary("grok-cli", {"GROK_BIN": "no-such-binary-fr051"}) is None
    with tempfile.TemporaryDirectory() as tmp:
        brief = Path(tmp) / "brief.md"
        brief.write_text("hello", encoding="utf-8", newline="\n")
        args = parser().parse_args(["--track", "tX", "--harness", "codex-cli", "--worktree", tmp,
                                    "--brief-file", str(brief), "--out-dir", tmp, "--dry-run"])
        assert launch(args, quiet=True) == 0
        meta = json.loads((Path(tmp) / "tX.meta.json").read_text(encoding="utf-8"))
        assert meta["status"] == "dry-run" and meta["env_caps"] == FR073_ENV
        args.dry_run = False
        assert launch(args, {"CODEX_BIN": "no-such-binary-fr051"}) == 4
        meta = json.loads((Path(tmp) / "tX.meta.json").read_text(encoding="utf-8"))
        assert meta["status"] == "harness-missing", "a missing binary is recorded, never silent"
    print("xharness_runner self-test OK")
    return 0


def main(argv=None):
    args = parser().parse_args(argv)
    if args.self_test:
        return self_test()
    missing = [name for name in ("track", "harness", "worktree", "brief_file", "out_dir") if not getattr(args, name)]
    if missing:
        print("xharness_runner: missing --" + ", --".join(m.replace("_", "-") for m in missing), file=sys.stderr)
        return 2
    if not Path(args.worktree).is_dir() or not Path(args.brief_file).is_file():
        print("xharness_runner: --worktree must be a directory and --brief-file a file", file=sys.stderr)
        return 2
    return launch(args)


if __name__ == "__main__":
    sys.exit(main())
