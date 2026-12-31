#!/usr/bin/env python3
"""resume_drill.py - rebuild the coordination fleet's state from the repository alone (FR-051).

A cold session (after a reboot, a crash or a new harness) runs this first. It reads only what
git and the checkout hold - never a session scratchpad - and reports:

  * the leader designation in refs/coord/leader (via `coord-core.py leader who --json`),
  * every worktree from `git worktree list --porcelain`, with ahead/behind against the base
    branch and its uncommitted (dirty or untracked) path count,
  * the machine locks `.tmp-cfd/SOLVER-BUSY` and `.tmp-cfd/JOIN-HOLD` (checkout and primary),
  * a pending OS reboot (`--check-reboot`; Windows registry, /var/run/reboot-required, or the
    injected probe CFD_REBOOT_PENDING=1|0 for tests),
  * open seam requests (`coord-core.py request list --json`),
  * unread cross-machine messages (`tools/xmsg.py unread --as <machine>`, never `--mark`) and
    the register's own `check`,
  * the newest ruling heading over every volume of the ruling register (coord_rulings.py),
  * whether every owner/coordinator script the runbook needs exists in the repository.

Dispatch verdict (the FR-051 pause gate, docs/design/durable-session-coordination.md §5):
  paused      a reboot is pending, or JOIN-HOLD is held   -> no new track starts
  restricted  SOLVER-BUSY is held                          -> only FR-073-capped, no-build tracks
  clear       none of the above
A probe that cannot be read is "not-checked" and never counts as clear for a reboot.

USAGE
  python tools/coord-owner/resume_drill.py [--repo <path>] [--base main] [--json] [--check-reboot]
  python tools/coord-owner/resume_drill.py --self-test

EXIT  0 dispatch clear or restricted · 3 dispatch paused · 1 a required script is missing · 2 usage
"""

import argparse
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "docs" / "ai-forward-pack" / "scripts"))
import coord_rulings  # noqa: E402  (the one definition of the register)

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[2]
LOCKS = ("SOLVER-BUSY", "JOIN-HOLD")
MACHINES = ("arm64", "x64-gpu")
# Every script the cold-resume runbook (design §4) calls. Relative to the repository root.
REQUIRED_SCRIPTS = (
    "docs/ai-forward-pack/scripts/coord-core.py",
    "docs/ai-forward-pack/scripts/coord-decide.py",
    "docs/ai-forward-pack/scripts/coord-mail.py",
    "docs/ai-forward-pack/scripts/coord-board.py",
    "docs/ai-forward-pack/scripts/audit-log.py",
    "docs/ai-forward-pack/scripts/conductor-join.py",
    "docs/ai-forward-pack/scripts/run-verify-gates.py",
    "docs/coordination/join.json",
    "tools/xmsg.py",
    "tools/dispatch-gate.py",
    "tools/readiness-ring.sh",
    "tools/coordination/join-when-quiet.sh",
    "tools/coord-owner/resume_drill.py",
    "tools/coord-owner/xharness_runner.py",
    "tools/coord-owner/measure_fleet_spend.py",
)
# Windows pending-reboot indicators (read-only). A key present = pending.
WINDOWS_REBOOT_KEYS = (
    r"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
    r"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
)


def run(cmd, cwd, timeout=60):
    """(returncode, stdout, stderr). A launch failure is returncode None, never a fake 0."""
    try:
        done = subprocess.run(cmd, cwd=str(cwd), capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=timeout)
    except (OSError, subprocess.TimeoutExpired) as exc:
        return None, "", str(exc)
    return done.returncode, done.stdout, done.stderr


def git(repo, *args):
    return run(["git", *args], repo)


def script(repo, relative):
    """The repository's own copy of a tool; this tool's checkout as the fallback (labelled)."""
    own = Path(repo) / relative
    if own.is_file():
        return own, "repo"
    return ROOT / relative, "drill-checkout"


def primary_root(repo):
    code, out, _ = git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir")
    if code != 0 or not out.strip():
        return None
    return Path(out.strip()).parent


def leader(repo):
    path, source = script(repo, "docs/ai-forward-pack/scripts/coord-core.py")
    code, out, err = run([sys.executable, str(path), "leader", "who", "--json"], repo)
    try:
        record = json.loads(out)
    except json.JSONDecodeError:
        return {"state": "not-checked", "reason": (err or out or "no output").strip()[:200],
                "returncode": code, "source": source}
    record.setdefault("state", "unknown")
    record["source"] = source
    return record


def open_requests(repo):
    path, source = script(repo, "docs/ai-forward-pack/scripts/coord-core.py")
    code, out, err = run([sys.executable, str(path), "request", "list", "--json"], repo)
    try:
        data = json.loads(out)
    except json.JSONDecodeError:
        return {"state": "not-checked", "reason": (err or out or "no output").strip()[:200],
                "source": source}
    rows = data.get("requests", [])
    return {"state": "ok", "count": len(rows), "overdue": sum(1 for r in rows if r.get("overdue")),
            "ids": [r.get("id") for r in rows], "source": source}


def parse_worktrees(text):
    trees, current = [], {}
    for line in text.splitlines():
        if not line.strip():
            if current:
                trees.append(current)
            current = {}
            continue
        key, _, value = line.partition(" ")
        current[key] = value if value else True
    if current:
        trees.append(current)
    return trees


def worktrees(repo, base):
    code, out, err = git(repo, "worktree", "list", "--porcelain")
    if code != 0:
        return {"state": "not-checked", "reason": err.strip()[:200], "trees": []}
    trees = []
    for raw in parse_worktrees(out):
        path = Path(raw.get("worktree", ""))
        tree = {"path": str(path), "head": raw.get("HEAD"),
                "branch": str(raw.get("branch", "")).replace("refs/heads/", "") or None,
                "detached": "detached" in raw, "locked": "locked" in raw}
        if not path.is_dir():
            tree.update(state="missing", dirty=None, ahead=None, behind=None)
            trees.append(tree)
            continue
        code, status, _ = git(path, "status", "--porcelain", "--untracked-files=all")
        tree["dirty"] = len([line for line in status.splitlines() if line.strip()]) if code == 0 else None
        code, counts, _ = git(path, "rev-list", "--left-right", "--count", "{}...HEAD".format(base))
        if code == 0 and len(counts.split()) == 2:
            behind, ahead = (int(n) for n in counts.split())
            tree.update(ahead=ahead, behind=behind)
        else:
            tree.update(ahead=None, behind=None)
        tree["state"] = "dirty" if tree["dirty"] else ("unpushed-work" if tree.get("ahead") else "clean")
        trees.append(tree)
    return {"state": "ok", "trees": trees}


def locks(roots, now=None):
    now = time.time() if now is None else now
    found = {}
    for name in LOCKS:
        found[name] = {"held": False}
        for root in roots:
            lock = Path(root) / ".tmp-cfd" / name
            if lock.is_file():
                text = lock.read_text(encoding="utf-8", errors="replace").strip().splitlines()
                found[name] = {"held": True, "where": str(lock), "note": (text[0] if text else "")[:200],
                               "age_seconds": round(now - lock.stat().st_mtime, 1)}
                break
    return found


def reboot_pending():
    """{"pending": True|False|None, "source", "indicators"}; None = not checked (never a guess)."""
    injected = os.environ.get("CFD_REBOOT_PENDING")
    if injected is not None:
        return {"pending": injected.strip() == "1", "source": "env:CFD_REBOOT_PENDING", "indicators": []}
    if sys.platform == "win32":
        try:
            import winreg
        except ImportError:
            return {"pending": None, "source": "winreg-unavailable", "indicators": []}
        hits = []
        for key in WINDOWS_REBOOT_KEYS:
            try:
                winreg.CloseKey(winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, key))
                hits.append(key.rsplit("\\", 1)[-1])
            except OSError:
                pass
        try:
            handle = winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"SYSTEM\CurrentControlSet\Control\Session Manager")
            try:
                value, _ = winreg.QueryValueEx(handle, "PendingFileRenameOperations")
                if value:
                    hits.append("PendingFileRenameOperations")
            finally:
                winreg.CloseKey(handle)
        except OSError:
            pass
        return {"pending": bool(hits), "source": "windows-registry", "indicators": hits}
    marker = Path("/var/run/reboot-required")
    return {"pending": marker.exists(), "source": str(marker), "indicators": [marker.name] if marker.exists() else []}


def xmsg(repo):
    path, source = script(repo, "tools/xmsg.py")
    register = Path(repo) / "docs" / "coordination" / "xmsg.jsonl"
    if not register.is_file():
        return {"state": "absent", "unread": {}, "source": source}
    code, out, _ = run([sys.executable, str(path), "--register", str(register), "check"], repo)
    unread = {}
    for me in MACHINES:
        rc, text, _ = run([sys.executable, str(path), "--register", str(register), "unread", "--as", me], repo)
        match = re.search(r"^(\d+) unread for ", text, re.M) if rc == 0 else None
        unread[me] = int(match.group(1)) if match else None
    return {"state": "ok" if code == 0 else "register-invalid", "check": out.strip()[:300],
            "unread": unread, "source": source}


def latest_ruling(repo):
    """The newest ruling over every volume. A broken register is `invalid`: the older number is never reported."""
    try:
        found = coord_rulings.rulings(Path(repo))
        if not coord_rulings.volumes(Path(repo)):
            return {"state": "absent"}
    except coord_rulings.RegisterError as exc:
        return {"state": "invalid", "code": exc.code, "detail": exc.detail[:200]}
    if not found:
        return {"state": "none"}
    best = max(found, key=lambda entry: entry.number)
    return {"state": "ok", "number": best.number, "title": best.title[:200]}


def required_scripts(repo):
    missing = [rel for rel in REQUIRED_SCRIPTS if not (Path(repo) / rel).is_file()]
    return {"required": len(REQUIRED_SCRIPTS), "missing": missing}


def dispatch_verdict(lock_state, reboot, check_reboot):
    reasons = []
    if check_reboot:
        if reboot["pending"] is None:
            reasons.append("reboot probe not checked ({})".format(reboot["source"]))
        elif reboot["pending"]:
            reasons.append("reboot pending ({})".format(", ".join(reboot["indicators"]) or reboot["source"]))
    if lock_state["JOIN-HOLD"]["held"]:
        reasons.append("JOIN-HOLD held")
    if reasons:
        return {"dispatch": "paused", "reasons": reasons}
    if lock_state["SOLVER-BUSY"]["held"]:
        return {"dispatch": "restricted",
                "reasons": ["SOLVER-BUSY held: FR-073 caps, no dotnet build beyond -m:2, CFD_TEST_ONLY checks only"]}
    return {"dispatch": "clear", "reasons": []}


def drill(repo, base="main", check_reboot=False):
    repo = Path(repo).resolve()
    primary = primary_root(repo)
    roots = [repo] + ([primary] if primary and primary.resolve() != repo else [])
    lock_state = locks(roots)
    reboot = reboot_pending() if check_reboot else {"pending": None, "source": "not-requested", "indicators": []}
    report = {
        "repo": str(repo), "primary": str(primary) if primary else None, "base": base,
        "scratchpad_free": True,
        "leader": leader(repo), "worktrees": worktrees(repo, base), "locks": lock_state,
        "reboot": reboot, "requests": open_requests(repo), "xmsg": xmsg(repo),
        "latest_ruling": latest_ruling(repo), "scripts": required_scripts(repo),
    }
    report.update(dispatch_verdict(lock_state, reboot, check_reboot))
    return report


def render(report):
    lines = ["resume drill: {} (base {})".format(report["repo"], report["base"])]
    lead = report["leader"]
    lines.append("leader: {} state={} epoch={}".format(lead.get("leader"), lead.get("state"), lead.get("epoch")))
    for tree in report["worktrees"]["trees"]:
        lines.append("worktree: {} [{}] {} ahead={} behind={} dirty={}".format(
            tree["path"], tree["branch"] or ("detached" if tree["detached"] else "-"), tree["state"],
            tree.get("ahead"), tree.get("behind"), tree.get("dirty")))
    for name, lock in report["locks"].items():
        lines.append("lock {}: {}".format(name, "held - " + lock["note"] if lock["held"] else "free"))
    lines.append("reboot pending: {} ({})".format(report["reboot"]["pending"], report["reboot"]["source"]))
    req = report["requests"]
    lines.append("open requests: {}".format(req.get("count", req["state"])))
    lines.append("xmsg unread: {} ({})".format(report["xmsg"].get("unread"), report["xmsg"]["state"]))
    rul = report["latest_ruling"]
    lines.append("latest ruling: {}".format("Ruling {} - {}".format(rul["number"], rul["title"]) if rul["state"] == "ok" else " ".join(filter(None, [rul["state"], rul.get("code")]))))
    scripts = report["scripts"]
    lines.append("scripts: {}/{} present{}".format(scripts["required"] - len(scripts["missing"]), scripts["required"],
                                                  "; missing " + ", ".join(scripts["missing"]) if scripts["missing"] else ""))
    lines.append("dispatch: {}{}".format(report["dispatch"], " - " + "; ".join(report["reasons"]) if report["reasons"] else ""))
    return "\n".join(lines)


def exit_code(report):
    if report["scripts"]["missing"]:
        return 1
    return 3 if report["dispatch"] == "paused" else 0


def self_test():
    free = {"SOLVER-BUSY": {"held": False}, "JOIN-HOLD": {"held": False}}
    busy = dict(free, **{"SOLVER-BUSY": {"held": True}})
    hold = dict(free, **{"JOIN-HOLD": {"held": True}})
    no_reboot = {"pending": False, "source": "t", "indicators": []}
    reboot = {"pending": True, "source": "t", "indicators": ["RebootPending"]}
    unknown = {"pending": None, "source": "t", "indicators": []}
    assert dispatch_verdict(free, no_reboot, True)["dispatch"] == "clear"
    assert dispatch_verdict(busy, no_reboot, True)["dispatch"] == "restricted"
    assert dispatch_verdict(hold, no_reboot, True)["dispatch"] == "paused"
    assert dispatch_verdict(busy, reboot, True)["dispatch"] == "paused", "a pending reboot outranks SOLVER-BUSY"
    assert dispatch_verdict(free, unknown, True)["dispatch"] == "paused", "an unread probe is never clear"
    assert dispatch_verdict(free, reboot, False)["dispatch"] == "clear", "the probe runs only with --check-reboot"
    porcelain = "worktree /r\nHEAD abc\nbranch refs/heads/main\n\nworktree /w\nHEAD def\ndetached\n"
    parsed = parse_worktrees(porcelain)
    assert [t["worktree"] for t in parsed] == ["/r", "/w"] and parsed[1]["detached"] is True
    assert exit_code({"scripts": {"missing": ["x"]}, "dispatch": "clear"}) == 1
    assert exit_code({"scripts": {"missing": []}, "dispatch": "paused"}) == 3
    print("resume_drill self-test OK")
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--repo", default=None, help="repository or worktree to inspect (default: git toplevel of cwd)")
    parser.add_argument("--base", default="main", help="branch for ahead/behind (default main)")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--check-reboot", action="store_true", help="pause dispatch while an OS reboot is pending")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    repo = args.repo
    if repo is None:
        code, out, _ = git(Path.cwd(), "rev-parse", "--show-toplevel")
        if code != 0:
            print("resume_drill: not inside a git repository; pass --repo", file=sys.stderr)
            return 2
        repo = out.strip()
    if not Path(repo).is_dir():
        print("resume_drill: --repo {} is not a directory".format(repo), file=sys.stderr)
        return 2
    report = drill(repo, args.base, args.check_reboot)
    print(json.dumps(report, indent=2, sort_keys=True) if args.json else render(report))
    return exit_code(report)


if __name__ == "__main__":
    sys.exit(main())
