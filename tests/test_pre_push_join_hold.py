"""tools/hooks/pre-push: refuse a push that updates refs/heads/main while .tmp-cfd/JOIN-HOLD stands
(defect class PUBLISHED-PAST-A-STOPPED-JOIN), except from the join itself (CFDW_JOIN_RUN=1 in the primary checkout).

Every case runs a real `git push` to a local bare repository with core.hooksPath pointing at tools/hooks.
"""
import os
import pathlib
import shutil
import subprocess
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]
HOOKS = ROOT / "tools" / "hooks"


def _git_env(extra: dict[str, str] | None = None) -> dict[str, str]:
    env = {k: v for k, v in os.environ.items()
           if not k.startswith("GIT_") and k != "CFDW_JOIN_RUN"}
    env.update({
        "GIT_AUTHOR_NAME": "t",
        "GIT_AUTHOR_EMAIL": "t@example.invalid",
        "GIT_COMMITTER_NAME": "t",
        "GIT_COMMITTER_EMAIL": "t@example.invalid",
    })
    if extra:
        env.update(extra)
    return env


def _git(cwd: pathlib.Path, *args: str, extra_env: dict[str, str] | None = None,
         check: bool = True) -> subprocess.CompletedProcess:
    done = subprocess.run(
        ["git", "-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", *args],
        cwd=str(cwd), capture_output=True, text=True, encoding="utf-8", errors="replace",
        env=_git_env(extra_env),
    )
    if check and done.returncode != 0:
        raise AssertionError(f"git {' '.join(args)} failed ({done.returncode}): {done.stdout}{done.stderr}")
    return done


def _commit(repo: pathlib.Path, rel: str, text: str, message: str) -> str:
    target = repo / rel
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(text, encoding="utf-8", newline="\n")
    _git(repo, "add", rel)
    _git(repo, "commit", "-q", "-m", message)
    return _git(repo, "rev-parse", "HEAD").stdout.strip()


def _ref_sha(bare: pathlib.Path, ref: str) -> str:
    done = _git(bare, "rev-parse", "--verify", "-q", ref, check=False)
    return done.stdout.strip() if done.returncode == 0 else ""


class PrePushJoinHoldTests(unittest.TestCase):
    def _make_world(self, tmp: str):
        base = pathlib.Path(tmp)
        bare = base / "remote.git"
        primary = base / "primary"
        linked = base / "linked"
        bare.mkdir()
        primary.mkdir()
        _git(bare, "init", "-q", "--bare")
        _git(primary, "init", "-q", "-b", "main")
        _git(primary, "remote", "add", "origin", str(bare))
        initial = _commit(primary, "a.txt", "initial\n", "initial")
        # Push initial main before enabling the hook so remote has a baseline commit.
        _git(primary, "push", "-q", "origin", "main")
        _git(primary, "checkout", "-q", "-b", "side")
        side_base = _commit(primary, "s.txt", "side base\n", "side base")
        _git(primary, "push", "-q", "origin", "side")
        _git(primary, "checkout", "-q", "main")
        # Point the clone at the tracked hooks under tools/hooks.
        _git(primary, "config", "core.hooksPath", str(HOOKS))
        _git(primary, "worktree", "add", "-q", "-b", "wt-branch", str(linked), "main")
        return bare, primary, linked, initial, side_base

    def _plant_hold(self, primary: pathlib.Path, owner: str = "runner-42 join-test 2027-01-01T00:00:00Z") -> pathlib.Path:
        hold = primary / ".tmp-cfd" / "JOIN-HOLD"
        hold.parent.mkdir(parents=True, exist_ok=True)
        hold.write_text(owner + "\n", encoding="utf-8", newline="\n")
        return hold

    def test_main_with_hold_is_refused_with_owner_and_remedy(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-hold-") as tmp:
            bare, primary, _, initial, _ = self._make_world(tmp)
            self._plant_hold(primary, "runner-42 join-42 2027-01-01T12:00:00Z")
            _commit(primary, "a.txt", "next\n", "next on main")
            push = _git(primary, "push", "origin", "main", check=False)
            combined = push.stdout + push.stderr
            self.assertNotEqual(0, push.returncode, combined)
            self.assertIn("runner-42 join-42 2027-01-01T12:00:00Z", combined)
            self.assertIn("HOLD-RELEASE", combined)
            self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))

    def test_main_with_hold_from_join_in_primary_succeeds(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-join-") as tmp:
            bare, primary, _, _, _ = self._make_world(tmp)
            self._plant_hold(primary)
            tip = _commit(primary, "a.txt", "joined\n", "join commit")
            # conductor-join.py step 9 pushes "<commit>:refs/heads/main" with CFDW_JOIN_RUN=1 in primary.
            push = _git(primary, "push", "origin", f"{tip}:refs/heads/main",
                        extra_env={"CFDW_JOIN_RUN": "1"}, check=False)
            self.assertEqual(0, push.returncode, push.stdout + push.stderr)
            self.assertEqual(tip, _ref_sha(bare, "refs/heads/main"))

    def test_another_branch_with_hold_succeeds_from_primary_and_worktree(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-other-") as tmp:
            bare, primary, linked, _, _ = self._make_world(tmp)
            self._plant_hold(primary)
            _git(primary, "checkout", "-q", "side")
            side_tip = _commit(primary, "s.txt", "side update\n", "side update")
            push1 = _git(primary, "push", "origin", "side", check=False)
            self.assertEqual(0, push1.returncode, push1.stdout + push1.stderr)
            self.assertEqual(side_tip, _ref_sha(bare, "refs/heads/side"))

            wt_tip = _commit(linked, "w.txt", "wt update\n", "wt update")
            push2 = _git(linked, "push", "origin", "wt-branch", check=False)
            self.assertEqual(0, push2.returncode, push2.stdout + push2.stderr)
            self.assertEqual(wt_tip, _ref_sha(bare, "refs/heads/wt-branch"))

    def test_main_without_hold_succeeds(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-nohold-") as tmp:
            bare, primary, _, _, _ = self._make_world(tmp)
            tip = _commit(primary, "a.txt", "normal\n", "normal main push")
            push = _git(primary, "push", "origin", "main", check=False)
            self.assertEqual(0, push.returncode, push.stdout + push.stderr)
            self.assertEqual(tip, _ref_sha(bare, "refs/heads/main"))

    def test_main_pushed_from_linked_worktree_refused_under_hold_even_with_join_var(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-wt-") as tmp:
            bare, primary, linked, initial, _ = self._make_world(tmp)
            hold = self._plant_hold(primary, "runner-99 join-99 2027-01-01T12:00:00Z")
            wt_tip = _commit(linked, "w.txt", "from wt\n", "from wt")
            for extra in (None, {"CFDW_JOIN_RUN": "1"}):
                push = _git(linked, "push", "origin", f"{wt_tip}:refs/heads/main",
                            extra_env=extra, check=False)
                combined = push.stdout + push.stderr
                self.assertNotEqual(0, push.returncode, f"extra={extra}: {combined}")
                self.assertIn("runner-99 join-99 2027-01-01T12:00:00Z", combined)
                self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))
            # Without the hold, pushing main from the linked worktree goes through.
            hold.unlink()
            push_ok = _git(linked, "push", "origin", f"{wt_tip}:refs/heads/main", check=False)
            self.assertEqual(0, push_ok.returncode, push_ok.stdout + push_ok.stderr)
            self.assertEqual(wt_tip, _ref_sha(bare, "refs/heads/main"))

    def test_two_refs_in_one_push_one_of_them_main_is_refused(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-two-") as tmp:
            bare, primary, _, initial, side_base = self._make_world(tmp)
            self._plant_hold(primary)
            _git(primary, "checkout", "-q", "side")
            _commit(primary, "s.txt", "side two\n", "side two")
            _git(primary, "checkout", "-q", "main")
            _commit(primary, "a.txt", "main two\n", "main two")
            push = _git(primary, "push", "origin", "side", "main", check=False)
            self.assertNotEqual(0, push.returncode, push.stdout + push.stderr)
            self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))
            self.assertEqual(side_base, _ref_sha(bare, "refs/heads/side"))

    def test_branch_deletion_with_hold_allows_other_branch_and_refuses_main(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-del-") as tmp:
            bare, primary, _, initial, _ = self._make_world(tmp)
            self._plant_hold(primary)
            del_side = _git(primary, "push", "origin", "--delete", "side", check=False)
            self.assertEqual(0, del_side.returncode, del_side.stdout + del_side.stderr)
            self.assertEqual("", _ref_sha(bare, "refs/heads/side"))

            del_main = _git(primary, "push", "origin", "--delete", "main", check=False)
            self.assertNotEqual(0, del_main.returncode, del_main.stdout + del_main.stderr)
            self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))

    def test_unreadable_hold_refuses_push_of_main_even_with_join_var(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-unreadable-") as tmp:
            bare, primary, _, initial, _ = self._make_world(tmp)
            # A directory at .tmp-cfd/JOIN-HOLD cannot be read as a hold file.
            (primary / ".tmp-cfd" / "JOIN-HOLD").mkdir(parents=True)
            _commit(primary, "a.txt", "blocked\n", "blocked")
            for extra in (None, {"CFDW_JOIN_RUN": "1"}):
                push = _git(primary, "push", "origin", "main", extra_env=extra, check=False)
                combined = push.stdout + push.stderr
                self.assertNotEqual(0, push.returncode, f"extra={extra}: {combined}")
                self.assertIn("join-hold-unreadable", combined)
                self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))

            # A file at .tmp-cfd prevents inspecting .tmp-cfd/JOIN-HOLD.
            shutil.rmtree(primary / ".tmp-cfd")
            (primary / ".tmp-cfd").write_text("not a dir\n", encoding="utf-8", newline="\n")
            push_file = _git(primary, "push", "origin", "main", extra_env={"CFDW_JOIN_RUN": "1"}, check=False)
            self.assertNotEqual(0, push_file.returncode, push_file.stdout + push_file.stderr)
            self.assertIn("join-hold-unreadable", push_file.stdout + push_file.stderr)
            self.assertEqual(initial, _ref_sha(bare, "refs/heads/main"))

    def test_no_checkout_named_by_git_refuses_push_of_main(self):
        with tempfile.TemporaryDirectory(prefix="pre-push-bare-") as tmp:
            base = pathlib.Path(tmp)
            src_bare = base / "src.git"
            dst_bare = base / "dst.git"
            seed = base / "seed"
            src_bare.mkdir()
            dst_bare.mkdir()
            seed.mkdir()
            _git(src_bare, "init", "-q", "--bare")
            _git(dst_bare, "init", "-q", "--bare")
            _git(seed, "init", "-q", "-b", "main")
            _commit(seed, "a.txt", "v1\n", "v1")
            _git(seed, "push", "-q", str(src_bare), "main")
            _git(seed, "push", "-q", str(dst_bare), "main")
            _commit(seed, "a.txt", "v2\n", "v2")
            _git(seed, "push", "-q", str(src_bare), "main")
            v1 = _ref_sha(dst_bare, "refs/heads/main")
            _git(src_bare, "config", "core.hooksPath", str(HOOKS))
            _git(src_bare, "remote", "add", "origin", str(dst_bare))
            # Pushing main from a bare repo (no checkout) must be refused.
            push_main = _git(src_bare, "push", "origin", "main", check=False)
            combined = push_main.stdout + push_main.stderr
            self.assertNotEqual(0, push_main.returncode, combined)
            self.assertIn("join-hold-unreadable", combined)
            self.assertEqual(v1, _ref_sha(dst_bare, "refs/heads/main"))
            # Pushing another branch from the same bare repo still goes through.
            push_other = _git(src_bare, "push", "origin", "refs/heads/main:refs/heads/other", check=False)
            self.assertEqual(0, push_other.returncode, push_other.stdout + push_other.stderr)


if __name__ == "__main__":
    unittest.main()
