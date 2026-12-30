"""Conditions 2 and 3 of Ruling 409 D7: may the rotation of the rulings register run between two joins?

  py -3.15 docs/proof/rulings-rotation/open_branches.py <rotated ref> [--source <repo>] [--pattern <glob>]

<rotated ref> is a commit of the source that holds `main` of that day with commit 5 (the rotation) on it. In a scratch
clone of the source: check 8 (`rejoin`) on that tree; then, for every local branch of the source that matches the
pattern and is not merged, `git merge-tree` with the rotated main, the derived index as the join derives it, the
citation check and check-docs. Exit 1 at the first red one. It writes only in the clone, which it removes.
"""
import argparse
import fnmatch
import importlib.util
import os
import shutil
import stat
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parents[3]
STEPS = (
    ("the docs index, as the join derives it", ["docs/ai-forward-pack/scripts/docs-graph.py", "derive"]),
    ("the citation check", ["docs/ai-forward-pack/scripts/verify-ruling-citations.py"]),
    ("check-docs", ["tools/check-docs.py"]),
)


def run(command, cwd):
    return subprocess.run([str(part) for part in command], cwd=cwd, capture_output=True, text=True, encoding="utf-8",
                          errors="replace")


def git(cwd, *args):
    done = run(["git", *args], cwd)  # the identity of this machine; none is made up
    if done.returncode != 0:
        raise SystemExit("git {} failed in {}: {}".format(" ".join(args), cwd, done.stderr.strip()))
    return done.stdout.strip()


def red(what, done):
    print("RED  {} (exit {})".format(what, done.returncode))
    print("\n".join((done.stdout + done.stderr).strip().splitlines()[-15:]))
    return 1


def remove(folder):
    def writable(function, path, _):
        os.chmod(path, stat.S_IWRITE)  # git keeps its objects read-only on Windows
        function(path)
    shutil.rmtree(folder, onexc=writable)


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def rejoin_of_this_register(clone, head):
    """Two made-up rulings on the rotated register, then `rejoin`: the bytes must be those of a register that was
    never split. Returns why not, or None. The clone is put back to `head`."""
    scripts = clone / "docs" / "ai-forward-pack" / "scripts"
    sys.path.insert(0, str(scripts))
    decide = load("coord_decide_of_the_clone", scripts / "coord-decide.py")
    number = max(r.number for r in decide.coord_rulings.rulings(clone)) + 1
    unsplit = clone.parent / "unsplit.md"
    unsplit.write_bytes(subprocess.run(["git", "show", head + "^:docs/notes/rulings.md"], cwd=clone, check=True,
                                       capture_output=True).stdout)
    target, _ = decide.open_next_volume(clone, number, "made up", "made-up text", "req-1", "rehearsal", 0)
    decide.append_ruling(target, number + 1, "made up", "more made-up text", "req-2", "rehearsal", 0)
    decide.append_ruling(unsplit, number, "made up", "made-up text", "req-1", "rehearsal", 0)
    decide.append_ruling(unsplit, number + 1, "made up", "more made-up text", "req-2", "rehearsal", 0)
    why = None
    done = run([sys.executable, scripts / "coord_rulings.py", "--root", clone, "rejoin"], clone)
    if done.returncode != 0:
        why = done
    elif (clone / "docs" / "notes" / "rulings.md").read_bytes() != unsplit.read_bytes():
        done.returncode, done.stderr = 1, "the bytes are not those of the unsplit register"
        why = done
    else:
        for what, step in STEPS[:2]:
            done = run([sys.executable, *step], clone)
            if done.returncode != 0:
                why = done
                break
    git(clone, "checkout", "-q", "-f", "--detach", head)
    git(clone, "clean", "-q", "-fdx")
    return why


def check(source, clone, rotated, pattern):
    git(source, "clone", "-q", "--no-hardlinks", source, clone)
    drivers = run(["git", "config", "--get-regexp", r"^merge\."], source).stdout.splitlines()
    for line in drivers:  # without them every derived file is a conflict
        git(clone, "config", *line.split(" ", 1))
    head = git(source, "rev-parse", "--verify", rotated + "^{commit}")
    git(clone, "checkout", "-q", "--detach", head)
    git(clone, "branch", "-f", "main", head)
    if not (clone / "docs" / "notes" / "rulings-register.md").is_file():
        print("RED  {} has no register page: it is not a rotated main".format(rotated))
        return 1
    done = run([sys.executable, "-m", "unittest", "tests.test_rulings_register.Rejoin"], clone)
    if done.returncode != 0:
        return red("check 8, the rejoin, on the rotated main", done)
    print("ok   check 8, the rejoin, on the rotated main {}".format(head[:8]))
    why = rejoin_of_this_register(clone, head)
    if why is not None:
        return red("rejoin of this register after two made-up rulings", why)
    print("ok   rejoin of this register after two made-up rulings: the unsplit bytes")
    branches = git(clone, "for-each-ref", "--no-merged", head, "--format=%(refname)", "refs/remotes/origin").splitlines()
    names = [ref[len("refs/remotes/origin/"):] for ref in branches]
    chosen = [name for name in names if fnmatch.fnmatch(name, pattern) and name != rotated]
    print("open branches ({}): {}".format(len(chosen), ", ".join(chosen) or "none"))
    print("unmerged and outside the pattern, not checked: {}".format(
        ", ".join(sorted(set(names) - set(chosen) - {rotated, "HEAD"})) or "none"))
    for name in chosen:
        merged = run(["git", "merge-tree", "--write-tree", head, "origin/" + name], clone)
        if merged.returncode != 0:
            red("{}: merge-tree with the rotated main".format(name), merged)
            plain = run(["git", "merge-tree", "--write-tree", head + "^", "origin/" + name], clone).returncode
            print("the same merge with the parent of the rotated main (no rotation): {}".format(
                "also a conflict" if plain else "clean"))
            return 1
        commit = git(clone, "commit-tree", merged.stdout.split()[0], "-p", head, "-p", "origin/" + name, "-m", name)
        git(clone, "checkout", "-q", "-f", "--detach", commit)
        git(clone, "clean", "-q", "-fdx")
        for what, step in STEPS:
            done = run([sys.executable, *step], clone)
            if done.returncode != 0:
                return red("{}: {}".format(name, what), done)
        print("ok   {}: merge, citations, check-docs".format(name), flush=True)
    print("GREEN  {} open branch(es)".format(len(chosen)))
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("rotated")
    parser.add_argument("--source", default=HERE, type=Path)
    parser.add_argument("--pattern", default="8w/*", help="the open track branches (default 8w/*)")
    args = parser.parse_args(argv)
    holder = Path(tempfile.mkdtemp(prefix="rulings-rotation-"))
    try:
        return check(args.source.resolve(), holder / "clone", args.rotated, args.pattern)
    finally:
        remove(holder)


if __name__ == "__main__":
    sys.exit(main())
