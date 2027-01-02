#!/usr/bin/env python3
"""prove.py - one claim, one row; its standing is computed, never typed (stdlib only).

A claim is worth its oracle, and an oracle nobody has seen fail proves nothing. So `check` runs each
claim's oracle twice in a scratch copy of the repository: once as it is (green), once with the claim's
planted fault in the code (it must fail). Both runs are appended to the register with the hashes of the
subject and the oracle, and a later change to either makes the claim `stale`.

  check  [--claim ID ...] [--record] [--jobs N]   run oracles; --record appends the runs
  gaps                                            every claim that is not proven, and what has no claim
  gate                                            exit 1 when the gaps are worse than the recorded limits
  receipt --host H --eval HE-nn                   oracle for a live claim: reads a harness-eval receipt
  self-test                                       the five ways a false claim used to pass; each is refused

Register: docs/proof/claims.jsonl, append-only. `{"kind": "claim"}` rows define (the last row for an id
wins); `{"kind": "run"}` rows are facts written by `check`; the last `{"kind": "limits"}` row is the ratchet.

Standing: `proven` = the oracle passed, checked at least one case, failed on the planted fault, and no hash
has changed since. `stale` = a hash changed. `refuted` = the oracle fails now. `unproven` = anything else.
Levels: E1 example, E2 property, E3 every case in a stated bound, E4 machine-checked, L live receipt. E3 and
E4 also need `link`, the oracle's own evidence that its model is the code.

An oracle prints `cases: N` or unittest's `Ran N tests`; exit 0 holds, 3 no evidence. Any other exit must
name what failed (`FAIL:`, `COUNTEREXAMPLE`, `NOT LINKED`): without that it is a crash, which refutes a green
run and never counts as noticing the planted fault.
"""
import argparse
import concurrent.futures
import datetime
import hashlib
import importlib.util
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

REGISTER = "docs/proof/claims.jsonl"
LEVELS = ("E1", "E2", "E3", "E4", "L")
REQUIRED = ("id", "statement", "level", "subject", "oracle", "oracle_files", "fault", "assumes")
STANDINGS = ("proven", "stale", "unproven", "refuted")
TIMEOUT = 240


class Bad(Exception):
    """The register cannot be trusted as it stands; nothing is computed from it."""


# ------------------------------------------------------------------ register

def problems_of(claim):
    out = ["no `{}`".format(key) for key in REQUIRED if key not in claim]
    if out:
        return out
    typed = sorted(set(claim) & {"standing", "proven", "status", "verified"})
    if typed:
        out.append("`{}` is typed by hand; a standing is computed".format(typed[0]))
    if claim["level"] not in LEVELS:
        out.append("level {} is not one of {}".format(claim["level"], ", ".join(LEVELS)))
    if claim["level"] in ("E3", "E4") and not claim.get("link"):
        out.append("a proof about a model needs `link`: how it is tied to the code")
    for key in ("subject", "oracle_files"):
        if not claim[key]:
            out.append("`{}` names nothing".format(key))
    fault = claim["fault"]
    if fault is not None and not all(isinstance(fault.get(key), str) for key in ("file", "find", "replace")):
        out.append("`fault` needs file, find and replace")
    return out


def parse_register_text(text, label=REGISTER):
    """({id: claim}, {id: last run}, limits) parsed from JSONL text. A row that does not parse stops everything."""
    claims, runs, limits = {}, {}, None
    for number, line in enumerate(text.splitlines(), 1):
        if not line.strip():
            continue
        try:
            row = json.loads(line)
            kind = row["kind"]
        except (ValueError, KeyError, TypeError) as exc:
            raise Bad("{}:{}: unreadable row ({})".format(label, number, type(exc).__name__)) from exc
        if kind == "claim":
            found = problems_of(row)
            if found:
                raise Bad("{}:{}: {}: {}".format(label, number, row.get("id"), "; ".join(found)))
            claims[row["id"]] = row
        elif kind == "run":
            runs[row["claim"]] = row
        elif kind == "limits":
            limits = row
        else:
            raise Bad("{}:{}: unknown kind {!r}".format(label, number, kind))
    if not claims:
        raise Bad("{} holds no claim: an empty register is a failure, not a clean one".format(label))
    return claims, runs, limits


def read_register(repo):
    """({id: claim}, {id: last run}, limits). A row that does not parse stops everything."""
    path = Path(repo) / REGISTER
    if not path.is_file():
        raise Bad("{} does not exist".format(REGISTER))
    return parse_register_text(path.read_text(encoding="utf-8"), REGISTER)


def digest(repo, names):
    """One hash over the files' content (line endings normalised). A missing file is part of the identity."""
    total = hashlib.sha256()
    for name in sorted(names):
        path = Path(repo) / name
        data = path.read_bytes().replace(b"\r\n", b"\n") if path.is_file() else b"absent"
        total.update(name.encode() + b"\0" + hashlib.sha256(data).digest())
    return total.hexdigest()


def identity(repo, claim):
    recipe = json.dumps([claim.get(key) for key in ("oracle", "fault", "statement", "level", "link", "assumes")],
                        sort_keys=True).encode()
    return {"subject_sha256": digest(repo, claim["subject"]), "oracle_sha256": digest(repo, claim["oracle_files"]),
            "recipe_sha256": hashlib.sha256(recipe).hexdigest()}


def standing_from_run(claim, run):
    """(standing, why) computed strictly from the claim definition and its last recorded run (no disk hashes)."""
    if run is None:
        return "unproven", "never checked"
    green, red = run["green"], run["red"]
    if green["result"] == "none":
        return "unproven", "the oracle has no evidence to judge"
    if green["result"] == "stale":
        return "stale", green["said"] or "the receipt was taken with other pack code"
    if green["result"] in ("fail", "crash"):    # an edit does not clear a failure; only a new check does
        return "refuted", "the oracle fails: {}".format(green["said"])
    if not green["cases"]:
        return "unproven", "the oracle checked 0 cases"
    if red is None:
        return "unproven", "no planted fault: this oracle has never been seen to fail"
    if red["result"] == "crash":
        return "unproven", "the planted fault crashes the oracle ({}): that is not noticing it".format(red["said"])
    if red["result"] != "fail":
        return "unproven", "the oracle does not notice the planted fault"
    return "proven", "{} cases on {}; fails on the planted fault".format(green["cases"], run["platform"])


def standing(repo, claim, run):
    """(standing, why). The only place a standing is decided."""
    word, why = standing_from_run(claim, run)
    if word != "proven":
        return word, why
    now = identity(repo, claim)
    changed = [key[:-7] for key in now if now[key] != run.get(key)]
    if changed:
        return "stale", "changed since the last check: " + ", ".join(changed)
    return word, why


# ------------------------------------------------------------------ running oracles

def copy_tree(repo, target):
    """The tracked and new files as they are now. The planted fault never touches the working tree."""
    listed = subprocess.run(["git", "-C", str(repo), "ls-files", "-z", "-co", "--exclude-standard"],
                            capture_output=True, check=True, timeout=60).stdout.decode("utf-8")
    names = [name for name in listed.split("\0") if name]
    if not names:
        raise Bad("git lists no files to copy")
    for name in names:
        source = Path(repo) / name
        if source.is_file() and not source.is_symlink():
            place = Path(target) / name
            place.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, place)


def cases_in(text):
    stated = re.findall(r"^cases: (\d+)\s*$", text, re.M)
    if stated:
        return int(stated[-1])
    ran = re.findall(r"^Ran (\d+) tests?", text, re.M)
    skipped = re.findall(r"skipped=(\d+)", text)
    return max(0, int(ran[-1]) - (int(skipped[-1]) if skipped else 0)) if ran else 0


def ask(tree, claim):
    argv = [sys.executable if part == "{python}" else part for part in claim["oracle"]]
    env = {k: v for k, v in os.environ.items() if not k.startswith(("AGENT_", "COORD_"))}
    env["PYTHONDONTWRITEBYTECODE"] = "1"      # a cached copy of the faulted file must never be run
    try:
        done = subprocess.run(argv, cwd=str(tree), env=env, capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=TIMEOUT)
    except (OSError, subprocess.TimeoutExpired) as exc:
        return {"result": "none", "cases": 0, "said": type(exc).__name__}
    text = done.stdout + "\n" + done.stderr
    lines = [line.strip() for line in text.splitlines() if line.strip()]
    named = [line for line in lines if line.startswith(("COUNTEREXAMPLE", "NOT LINKED", "FAIL:", "STALE:"))]
    result = {0: "pass", 3: "none", 4: "stale"}.get(done.returncode, "fail" if named else "crash")
    return {"result": result, "cases": cases_in(text), "said": (named or lines[-1:] or ["(no output)"])[0][:200]}


def plant(tree, fault):
    """Apply the fault; returns the original bytes. The text must occur exactly once and still compile."""
    path = Path(tree) / fault["file"]
    before = path.read_bytes()
    text = before.decode("utf-8").replace("\r\n", "\n")
    if text.count(fault["find"]) != 1:
        raise Bad("the fault's text occurs {} times in {}".format(text.count(fault["find"]), fault["file"]))
    text = text.replace(fault["find"], fault["replace"])
    if path.suffix == ".py":
        try:
            compile(text, fault["file"], "exec")
        except SyntaxError as exc:
            raise Bad("the faulted {} does not compile: a crash is not a caught fault".format(fault["file"])) from exc
    path.write_bytes(text.encode("utf-8"))
    return before


def check_one(tree, claim):
    row = dict({"kind": "run", "claim": claim["id"], "platform": sys.platform,
                "python": ".".join(map(str, sys.version_info[:3])),
                "at": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds")},
               **identity(tree, claim))      # the copy that is tested, never the live tree beside it
    row["green"], row["red"] = ask(tree, claim), None
    if row["green"]["result"] == "pass" and claim["fault"]:
        before = plant(tree, claim["fault"])
        try:
            row["red"] = ask(tree, claim)
        finally:
            (Path(tree) / claim["fault"]["file"]).write_bytes(before)
    return row


def check(repo, claims, jobs):
    """{id: run row}. Each worker owns one scratch copy, so a planted fault meets only its own oracle."""
    groups = [group for group in (claims[index::jobs] for index in range(jobs)) if group]

    def work(group):
        with tempfile.TemporaryDirectory(prefix="aif-prove-", ignore_cleanup_errors=True) as folder:
            copy_tree(repo, folder)
            return {claim["id"]: check_one(folder, claim) for claim in group}

    rows = {}
    with concurrent.futures.ThreadPoolExecutor(max(1, len(groups))) as pool:
        for part in pool.map(work, groups):
            rows.update(part)
    return rows


# ------------------------------------------------------------------ gaps

def survey(repo, claims, runs):
    return {key: standing(repo, claim, runs.get(key)) for key, claim in sorted(claims.items())}


def unclaimed(repo, claims):
    """Pack scripts and hooks no claim names: behaviour people rely on, with nothing recorded about it."""
    named = {name for claim in claims.values() for name in claim["subject"]}
    if (Path(repo) / ".git").exists():
        try:
            listed = subprocess.run(
                ["git", "-C", str(repo), "ls-files", "-z", "--",
                 "pack/scripts", "pack/adapters/hooks",
                 "docs/ai-forward-pack/scripts", "docs/ai-forward-pack/hooks"],
                capture_output=True, timeout=60,
            )
        except (OSError, subprocess.TimeoutExpired) as exc:
            raise Bad("git ls-files failed ({}); pack script count NOT CHECKED".format(type(exc).__name__)) from exc
        if listed.returncode != 0:
            raise Bad("git ls-files exited {}; pack script count NOT CHECKED".format(listed.returncode))
        tracked = [name for name in listed.stdout.decode("utf-8").split("\0") if name]
        src_folders = ("pack/scripts", "pack/adapters/hooks")
        inst_folders = ("docs/ai-forward-pack/scripts", "docs/ai-forward-pack/hooks")
        src_found = sorted(
            name for name in tracked
            if name.endswith(".py")
            and any(name.startswith(f + "/") and "/" not in name[len(f) + 1:] for f in src_folders)
        )
        found = src_found or sorted(
            name for name in tracked
            if name.endswith(".py")
            and any(name.startswith(f + "/") and "/" not in name[len(f) + 1:] for f in inst_folders)
        )
    else:
        folders = [f for f in ("pack/scripts", "pack/adapters/hooks") if (Path(repo) / f).is_dir()] \
            or ["docs/ai-forward-pack/scripts", "docs/ai-forward-pack/hooks"]
        found = [folder + "/" + path.name for folder in folders if (Path(repo) / folder).is_dir()
                 for path in sorted((Path(repo) / folder).iterdir()) if path.suffix == ".py"]
    if not found:
        raise Bad("no tracked pack script was found to survey")
    return [name for name in found if name not in named], len(found)


LEVEL_RANK = {"E1": 1, "E2": 2, "E3": 3, "E4": 4}


def ratchet_problems(base_claims, base_limits, head_claims, head_limits, base_label="main"):
    """Return every way the head register dropped a claim, weakened a claim, or relaxed a limit vs base."""
    out = []
    for cid in sorted(set(base_claims) - set(head_claims)):
        out.append("claim dropped vs {}: {}".format(base_label, cid))
    for cid in sorted(set(base_claims) & set(head_claims)):
        base_c, head_c = base_claims[cid], head_claims[cid]
        if base_c.get("fault") is not None and head_c.get("fault") is None:
            out.append("planted fault removed vs {}: {}".format(base_label, cid))
        b_lvl, h_lvl = base_c["level"], head_c["level"]
        if b_lvl != h_lvl:
            if b_lvl == "L" or (b_lvl in LEVEL_RANK and h_lvl in LEVEL_RANK and LEVEL_RANK[h_lvl] < LEVEL_RANK[b_lvl]):
                out.append("claim level lowered vs {}: {} ({} -> {})".format(base_label, cid, b_lvl, h_lvl))
    if base_limits is not None:
        if head_limits is None:
            out.append("limits row removed vs {}".format(base_label))
        else:
            if head_limits["unclaimed"] > base_limits["unclaimed"]:
                out.append("unclaimed limit raised vs {}: {} -> {}".format(
                    base_label, base_limits["unclaimed"], head_limits["unclaimed"]))
            base_known = base_limits.get("known") or {}
            head_known = head_limits.get("known") or {}
            for word in ("refuted", "stale", "unproven"):
                added = sorted(set(head_known.get(word, [])) - set(base_known.get(word, [])))
                for cid in added:
                    out.append("known[{}] exemption added vs {}: {}".format(word, base_label, cid))
    return out


def resolve_baseline(repo, head_ref="HEAD", explicit_base=None):
    """ONE baseline rule for gate, ratchet, and idle-glob checks.

    Returns (base_commit, base_label, not_checked_reason):
    - Shallow clone or no distinct baseline: (None, "", reason) -> callers print NOT CHECKED and exit 0.
    - Merge commit (exact join merge on main or detached CI checkout): first parent (`HEAD^1`).
    - Feature branch (including one that merged origin/main into itself): merge-base with `origin/main`.
    - Explicit `--base <ref>`: verifies both refs exist (raises Bad if invalid) and compares against that commit.
    """
    def _git(*git_args):
        return subprocess.run(
            ["git", "-C", str(repo), *git_args],
            capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=30,
        )

    if explicit_base:
        try:
            head_ok = _git("rev-parse", "--verify", "--quiet", head_ref + "^{commit}")
            base_ok = _git("rev-parse", "--verify", "--quiet", explicit_base + "^{commit}")
        except (OSError, subprocess.TimeoutExpired) as exc:
            raise Bad("git failed resolving {}..{} ({}); NOT CHECKED".format(
                explicit_base, head_ref, type(exc).__name__)) from exc
        if head_ok.returncode != 0:
            raise Bad("ref {!r} does not exist; NOT CHECKED".format(head_ref))
        if base_ok.returncode != 0:
            raise Bad("ref {!r} does not exist; NOT CHECKED".format(explicit_base))
        return base_ok.stdout.strip(), explicit_base, None

    if not (Path(repo) / ".git").exists():
        return None, "", "no git repository at {}".format(repo)
    try:
        head_ok = _git("rev-parse", "--verify", "--quiet", head_ref + "^{commit}")
        if head_ok.returncode != 0 or not head_ok.stdout.strip():
            return None, "", "no readable git commit at {}".format(head_ref)
        head_sha = head_ok.stdout.strip()

        shallow = _git("rev-parse", "--is-shallow-repository")
        if shallow.returncode != 0:
            return None, "", "git could not determine clone depth"
        if shallow.stdout.strip().lower() == "true":
            return None, "", "shallow clone; full history (fetch-depth: 0) required for baseline comparison"

        p2 = _git("rev-parse", "--verify", "--quiet", head_ref + "^2^{commit}")
        is_merge = p2.returncode == 0
        p1_sha = None
        if is_merge:
            p1 = _git("rev-parse", "--verify", "--quiet", head_ref + "^1^{commit}")
            if p1.returncode == 0 and p1.stdout.strip():
                p1_sha = p1.stdout.strip()

        orig = _git("rev-parse", "--verify", "--quiet", "refs/remotes/origin/main^{commit}")
        origin_sha = orig.stdout.strip() if orig.returncode == 0 and orig.stdout.strip() else None

        # Exact join merge commit (at or synced with origin/main, or local merge without remote):
        # compare against first parent (pre-join main), never self-comparing HEAD with HEAD.
        if is_merge and p1_sha and (origin_sha is None or origin_sha == head_sha or p1_sha == origin_sha):
            return p1_sha, "HEAD^1", None

        if origin_sha is not None and origin_sha != head_sha:
            mb = _git("merge-base", "refs/remotes/origin/main", head_ref)
            if mb.returncode != 0 or not mb.stdout.strip():
                return None, "", "no merge base with origin/main"
            mb_sha = mb.stdout.strip()
            if mb_sha == head_sha:
                if is_merge and p1_sha:
                    return p1_sha, "HEAD^1", None
                return None, "", "HEAD is an ancestor of origin/main; no distinct merge base"
            return mb_sha, "origin/main", None

        if origin_sha == head_sha:
            return None, "", "HEAD matches origin/main; no distinct baseline (use --all for a full check on main)"
        return None, "", "origin/main not found; use --all for a full check without a baseline"
    except (OSError, subprocess.TimeoutExpired) as exc:
        return None, "", "git failed resolving baseline ({})".format(type(exc).__name__)


def _base_gate_snapshot(repo, base_commit):
    """Return (base_table, base_bare_count, not_checked_reason) at a verified non-shallow baseline commit.

    - Unreadable base tree, register, or pack-script inventory -> (None, None, reason) so the caller prints
      NOT CHECKED and exits 0 (same as no base; never turns an inherited finding red).
    - If docs/proof/claims.jsonl did not exist yet at base_commit (this branch introduces it), returns
      ({}, 0, None) so every finding on the introducing branch is treated as new.
    """
    try:
        reg_entry = subprocess.run(
            ["git", "-C", str(repo), "ls-tree", "-z", base_commit, "--", REGISTER],
            capture_output=True, timeout=30,
        )
    except (OSError, subprocess.TimeoutExpired) as exc:
        return None, None, "baseline tree unreadable ({})".format(type(exc).__name__)
    if reg_entry.returncode != 0:
        return None, None, "baseline tree unreadable at {}".format(base_commit[:9])
    if not reg_entry.stdout:
        return {}, 0, None

    try:
        shown = subprocess.run(
            ["git", "-C", str(repo), "show", "{}:{}".format(base_commit, REGISTER)],
            capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=30,
        )
    except (OSError, subprocess.TimeoutExpired) as exc:
        return None, None, "baseline register unreadable ({})".format(type(exc).__name__)
    if shown.returncode != 0:
        return None, None, "baseline register unreadable at {}".format(base_commit[:9])
    try:
        base_claims, base_runs, _base_limits = parse_register_text(
            shown.stdout, "{}:{}".format(base_commit[:9], REGISTER)
        )
    except Bad as exc:
        return None, None, "baseline register unreadable ({})".format(exc)
    base_table = {cid: standing_from_run(claim, base_runs.get(cid)) for cid, claim in base_claims.items()}

    try:
        listed = subprocess.run(
            ["git", "-C", str(repo), "ls-tree", "-r", "--name-only", "-z", base_commit, "--",
             "pack/scripts", "pack/adapters/hooks",
             "docs/ai-forward-pack/scripts", "docs/ai-forward-pack/hooks"],
            capture_output=True, timeout=30,
        )
    except (OSError, subprocess.TimeoutExpired) as exc:
        return None, None, "baseline pack script inventory unreadable ({})".format(type(exc).__name__)
    if listed.returncode != 0:
        return None, None, "baseline pack script inventory unreadable at {}".format(base_commit[:9])
    tracked = [name for name in listed.stdout.decode("utf-8", errors="replace").split("\0") if name]
    src_folders = ("pack/scripts", "pack/adapters/hooks")
    inst_folders = ("docs/ai-forward-pack/scripts", "docs/ai-forward-pack/hooks")
    src_found = [n for n in tracked if n.endswith(".py")
                 and any(n.startswith(f + "/") and "/" not in n[len(f) + 1:] for f in src_folders)]
    base_scripts = src_found or [n for n in tracked if n.endswith(".py")
                                 and any(n.startswith(f + "/") and "/" not in n[len(f) + 1:] for f in inst_folders)]
    base_named = {name for claim in base_claims.values() for name in claim["subject"]}
    return base_table, sum(1 for name in base_scripts if name not in base_named), None


def over_limit(claims, table, bare, limits, base_table=None, base_bare_count=None):
    """Return (worse, warnings) comparing head findings against limits and an optional baseline snapshot.

    - A stale receipt warns everywhere and never stops a join.
    - When a baseline snapshot is supplied, any finding already present at the base (inherited unrun,
      inherited refuted, inherited over-cap count) warns and exits 0; only NEW findings are red.
    - When base_table is None (`--all`, daily run on main), every unrun, refuted, or over-cap finding is red.
    """
    if limits is None:
        return ["no limits row is recorded"], []
    worse, warnings = [], []
    for key, (word, why) in table.items():
        if word == "proven":
            continue
        if word == "stale":
            warnings.append("{} is stale ({})".format(key, why))
            continue
        if key in limits["known"].get(word, []):
            continue
        if base_table is not None and key in base_table and base_table[key][0] == word:
            warnings.append("{} is {} (inherited from baseline; {})".format(key, word, why))
            continue
        worse.append("{} is {} ({})".format(key, word, why))
    if len(bare) > limits["unclaimed"]:
        if base_bare_count is not None and len(bare) <= base_bare_count:
            warnings.append("{} scripts have no claim (cap {}, inherited from baseline {})".format(
                len(bare), limits["unclaimed"], base_bare_count))
        else:
            worse.append("{} scripts have no claim; the limit is {}".format(len(bare), limits["unclaimed"]))
    return worse, warnings


def show(claims, table):
    for word in ("refuted", "stale", "unproven", "proven"):
        for key, (got, why) in table.items():
            if got == word:
                print("{:<9} {:<2} {}\n             {}\n             {}".format(
                    word.upper(), claims[key]["level"], key, claims[key]["statement"], why))
    print("\n" + ", ".join("{} {}".format(sum(1 for got, _ in table.values() if got == word), word)
                           for word in STANDINGS))


# ------------------------------------------------------------------ commands

def repo_root():
    here = Path.cwd().resolve()
    for folder in (here, *here.parents):
        if (folder / ".git").exists() or (folder / REGISTER).is_file():
            return folder
    raise Bad("no repository above {}".format(here))


def cmd_check(args):
    repo = repo_root()
    claims, runs, _limits = read_register(repo)
    missing = sorted(set(args.claim or ()) - set(claims))
    if missing:
        raise Bad("no such claim: {}".format(", ".join(missing)))
    if getattr(args, "stale", False):
        current = survey(repo, claims, runs)
        wanted = sorted(k for k, (word, _why) in current.items() if word == "stale")
        if args.claim:
            wanted = [k for k in wanted if k in set(args.claim)]
        if not wanted:
            print("0 stale claims to check")
            return 0
        picked = {key: claims[key] for key in wanted}
    else:
        picked = {key: claims[key] for key in sorted(args.claim or claims)}
    rows = check(repo, list(picked.values()), args.jobs)
    table = survey(repo, picked, rows)
    show(picked, table)
    if args.record:
        with open(repo / REGISTER, "a", encoding="utf-8", newline="\n") as handle:
            for key in sorted(rows):
                handle.write(json.dumps(rows[key], sort_keys=True) + "\n")
        print("recorded {} runs in {}".format(len(rows), REGISTER))
    return 0 if all(word == "proven" for word, _why in table.values()) else 1


def cmd_ratchet(args):
    """Compare committed head and base claim registers (never an in-memory merge, never self-comparing)."""
    repo = repo_root()
    head_ref = getattr(args, "head", None) or "HEAD"
    base_commit, base_label, not_checked = resolve_baseline(repo, head_ref=head_ref, explicit_base=args.base)
    if not_checked is not None:
        print("NOT CHECKED: claims ratchet skipped ({})".format(not_checked))
        return 0
    try:
        base_entry = subprocess.run(
            ["git", "-C", str(repo), "ls-tree", "-z", base_commit, "--", REGISTER],
            capture_output=True, timeout=30,
        )
        if base_entry.returncode != 0:
            print("NOT CHECKED: claims ratchet skipped (baseline tree unreadable at {})".format(base_commit[:9]))
            return 0
        if not base_entry.stdout:
            print("claims ratchet: {} not yet in {} ({}); skipped".format(REGISTER, base_label, base_commit[:9]))
            return 0
        base_shown = subprocess.run(["git", "-C", str(repo), "show", "{}:{}".format(base_commit, REGISTER)],
                                    capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=30)
        if base_shown.returncode != 0:
            print("NOT CHECKED: claims ratchet skipped (baseline register unreadable at {})".format(base_commit[:9]))
            return 0
        head_exists = subprocess.run(["git", "-C", str(repo), "cat-file", "-e", "{}:{}".format(head_ref, REGISTER)],
                                     capture_output=True, timeout=30)
        if head_exists.returncode != 0:
            print("  FAIL {} removed in {} vs {}".format(REGISTER, head_ref, base_label))
            return 1
        head_shown = subprocess.run(["git", "-C", str(repo), "show", "{}:{}".format(head_ref, REGISTER)],
                                    capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=30)
    except (OSError, subprocess.TimeoutExpired) as exc:
        print("NOT CHECKED: claims ratchet skipped (git failed reading baseline: {})".format(type(exc).__name__))
        return 0
    if head_shown.returncode != 0:
        raise Bad("git show {}:{} failed; claims ratchet NOT CHECKED".format(head_ref, REGISTER))
    try:
        base_claims, _base_runs, base_limits = parse_register_text(base_shown.stdout, "{}:{}".format(base_label, REGISTER))
    except Bad as exc:
        print("NOT CHECKED: claims ratchet skipped (baseline register unreadable: {})".format(exc))
        return 0
    head_claims, _head_runs, head_limits = parse_register_text(head_shown.stdout, "{}:{}".format(head_ref, REGISTER))
    found = ratchet_problems(base_claims, base_limits, head_claims, head_limits, base_label)
    for line in found:
        print("  FAIL {}".format(line))
    if found:
        return 1
    print("claims ratchet ok ({} vs {} {}): {} claims, unclaimed limit {}".format(
        head_ref, base_label, base_commit[:9], len(head_claims), head_limits["unclaimed"] if head_limits else "none"))
    return 0


def cmd_gaps(_args):
    repo = repo_root()
    claims, runs, _limits = read_register(repo)
    table = survey(repo, claims, runs)
    show(claims, table)
    bare, total = unclaimed(repo, claims)
    print("{} of {} pack scripts and hooks have no claim: {}".format(
        len(bare), total, ", ".join(Path(name).stem for name in bare)))
    return 0 if not bare and all(word == "proven" for word, _why in table.values()) else 1


def cmd_gate(args):
    repo = repo_root()
    claims, runs, limits = read_register(repo)
    table = survey(repo, claims, runs)
    bare, total = unclaimed(repo, claims)
    print("claims: {}; {} of {} scripts have no claim".format(
        ", ".join("{} {}".format(sum(1 for got, _ in table.values() if got == word), word) for word in STANDINGS),
        len(bare), total))
    if getattr(args, "all", False):
        base_table, base_bare_count = None, None
    else:
        base_commit, _base_label, not_checked = resolve_baseline(repo, explicit_base=getattr(args, "base", None))
        if not_checked is not None:
            print("NOT CHECKED: prove.py gate baseline skipped ({})".format(not_checked))
            return 0
        base_table, base_bare_count, snap_err = _base_gate_snapshot(repo, base_commit)
        if snap_err is not None:
            print("NOT CHECKED: prove.py gate baseline skipped ({})".format(snap_err))
            return 0
    worse, warnings = over_limit(claims, table, bare, limits, base_table=base_table, base_bare_count=base_bare_count)
    for line in warnings:
        print("  warning: {}".format(line))
    for line in worse:
        print("  FAIL {}".format(line))
    if worse:
        print("Run `prove.py check --record` after a change to a claim's code or oracle. Raise a limit only on purpose.")
    return 1 if worse else 0


def cmd_receipt(args):
    """Exit 0 only for a passing verdict that was computed with the pack code that is here now."""
    here = Path(__file__).resolve().parent
    spec = importlib.util.spec_from_file_location("prove_harness_eval", str(here / "harness-eval.py"))
    evals = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = evals
    spec.loader.exec_module(evals)
    repo = Path.cwd()
    found = evals.previous(repo, args.host)
    verdict = ((found or {}).get("evals", {}).get(args.eval) or {}).get("verdict")
    if verdict in (None, "inconclusive", "not-applicable"):
        print("receipt: {} {}: {}".format(args.host, args.eval, verdict or "no receipt"))
        return 3
    if found["pack_sha256"] != evals.pack_digest(repo):
        print("cases: 1\nSTALE: the {} receipt was taken with other pack code".format(args.host))
        return 4
    print("cases: 1\n{}: {} {} {} is {}".format("receipt" if verdict == "pass" else "FAIL", args.host,
                                                found["version"], args.eval, verdict))
    return 0 if verdict == "pass" else 1


# ------------------------------------------------------------------ self-test: false claims that used to pass

def _toy(folder, body, rows=(), **change):
    """A small repository with one claim about `double`, and the named parts replaced."""
    folder = Path(folder)
    (folder / "docs/proof").mkdir(parents=True)
    (folder / "code.py").write_text("def double(n):\n    return n * 2\n", encoding="utf-8", newline="\n")
    (folder / "oracle.py").write_text(body, encoding="utf-8", newline="\n")
    claim = dict({"kind": "claim", "id": "toy", "statement": "double(n) is n + n", "level": "E1",
                  "subject": ["code.py"], "oracle": ["{python}", "oracle.py"], "oracle_files": ["oracle.py"],
                  "fault": {"file": "code.py", "find": "n * 2", "replace": "n * 3"}, "assumes": []}, **change)
    (folder / REGISTER).write_text("".join(json.dumps(row) + "\n" for row in [claim, *rows]), encoding="utf-8",
                                   newline="\n")
    subprocess.run(["git", "init", "-q", str(folder)], check=True, capture_output=True, timeout=60)
    return folder


ORACLE = ("import importlib.util, sys\nspec = importlib.util.spec_from_file_location('c', 'code.py')\n"
          "m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)\n"
          "seen = [m.double(n) == n + n for n in range(1, {n})]\nprint('cases:', len(seen))\n"
          "print('' if all(seen) else 'FAIL: double'); sys.exit(0 if all(seen) else 1)\n")


def _judge(folder):
    claims, _runs, _limits = read_register(folder)
    return survey(folder, claims, check(folder, list(claims.values()), 1))["toy"][0]


def cmd_self_test(_args):
    wrong = []

    def expect(name, want, make):
        with tempfile.TemporaryDirectory(prefix="aif-prove-", ignore_cleanup_errors=True) as base:
            try:
                got = make(base)
            except Bad as exc:
                got = "refused: {}".format(exc)
        if not got.startswith(want):
            wrong.append("FAIL: {}: want {}, got {}".format(name, want, got))

    def broken_since(base):
        _toy(base, ORACLE.format(n=4))
        (Path(base) / "code.py").write_text("def double(n):\n    return 0\n", encoding="utf-8", newline="\n")
        return _judge(base)

    def other_subject(base):
        folder = _toy(base, ORACLE.format(n=4))
        claims, _runs, _limits = read_register(folder)
        rows = check(folder, list(claims.values()), 1)
        (folder / "code.py").write_text("def double(n):\n    return n + n  # edited\n", encoding="utf-8", newline="\n")
        return survey(folder, claims, rows)["toy"][0]

    def edited_during_the_check(base):
        folder = _toy(base, ORACLE.format(n=4))
        claims, _runs, _limits = read_register(folder)
        with tempfile.TemporaryDirectory(prefix="aif-prove-", ignore_cleanup_errors=True) as copy:
            copy_tree(folder, copy)
            (folder / "code.py").write_text("def double(n):\n    return 0\n", encoding="utf-8", newline="\n")
            return survey(folder, claims, {"toy": check_one(copy, claims["toy"])})["toy"][0]

    def edited_after_a_failure(base):
        folder = _toy(base, ORACLE.format(n=4))
        (folder / "code.py").write_text("def double(n):\n    return 0\n", encoding="utf-8", newline="\n")
        claims, _runs, _limits = read_register(folder)
        rows = check(folder, list(claims.values()), 1)
        (folder / "code.py").write_text("def double(n):\n    return 0  # x\n", encoding="utf-8", newline="\n")
        return survey(folder, claims, rows)["toy"][0]

    blind = ORACLE.format(n=4).replace("m.double(n) == n + n", "m.double(n) is not None")
    expect("a sound claim", "proven", lambda base: _judge(_toy(base, ORACLE.format(n=4))))
    expect("1a the record says proven", "refused", lambda base: _judge(_toy(base, ORACLE.format(n=4), standing="proven")))
    expect("1b the record is old and the code is broken", "refuted", broken_since)
    expect("2 a name is cited, nothing is checked", "unproven",
           lambda base: _judge(_toy(base, "import sys\nassert 'double' in open('code.py').read()\nprint('cases: 1')\n")))
    expect("3 the check cannot fail", "unproven", lambda base: _judge(_toy(base, "print('cases: 9')\n")))
    expect("3b no fault was ever planted", "unproven",
           lambda base: _judge(_toy(base, ORACLE.format(n=4), fault=None)))
    expect("4 the result belongs to other code", "stale", other_subject)
    expect("5 the scan read nothing", "unproven", lambda base: _judge(_toy(base, ORACLE.format(n=1))))
    expect("6 a model with no link to the code", "refused",
           lambda base: _judge(_toy(base, ORACLE.format(n=4), level="E3")))
    expect("7 the fault only breaks the syntax", "refused", lambda base: _judge(_toy(
        base, ORACLE.format(n=4), fault={"file": "code.py", "find": "n * 2", "replace": "n *"})))
    expect("8 the fault only crashes the oracle", "unproven", lambda base: _judge(_toy(
        base, blind, fault={"file": "code.py", "find": "n * 2", "replace": "n * nope"})))
    expect("9 the code was edited while it was checked", "stale", edited_during_the_check)
    expect("10 an edit hides a failure", "refuted", edited_after_a_failure)
    print("\n".join(wrong) or "cases: 13\nself-test: a sound claim is proven; 12 false ones are not")
    return 1 if wrong else 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    run = commands.add_parser("check")
    run.set_defaults(run=cmd_check)
    run.add_argument("--claim", action="append", help="only this claim (repeatable)")
    run.add_argument("--stale", action="store_true", help="only claims whose standing is stale")
    run.add_argument("--record", action="store_true", help="append the runs to the register")
    run.add_argument("--jobs", type=int, default=4, help="scratch copies used at once (default 4)")
    commands.add_parser("gaps").set_defaults(run=cmd_gaps)
    gate = commands.add_parser("gate")
    gate.set_defaults(run=cmd_gate)
    gate.add_argument("--all", action="store_true", help="enforce all unrun/refuted/over-cap findings with no baseline (daily main run)")
    gate.add_argument("--base", help="explicit baseline git ref (default merge-base with origin/main or HEAD^1)")
    ratchet = commands.add_parser("ratchet")
    ratchet.set_defaults(run=cmd_ratchet)
    ratchet.add_argument("--base", help="baseline git ref to compare against (default origin/main / HEAD^1)")
    ratchet.add_argument("--head", help="head git ref to compare (default HEAD)")
    commands.add_parser("self-test").set_defaults(run=cmd_self_test)
    live = commands.add_parser("receipt")
    live.set_defaults(run=cmd_receipt)
    live.add_argument("--host", required=True)
    live.add_argument("--eval", required=True)
    args = parser.parse_args(argv)
    try:
        return args.run(args)
    except Bad as exc:
        print("PROVE-NOT-CHECKED  {}".format(exc), file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
