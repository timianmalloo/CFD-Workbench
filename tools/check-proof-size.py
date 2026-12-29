#!/usr/bin/env python3
"""FR-234 (Ruling 376 D7): fail when tracked files under docs/proof exceed 1 MiB outside a shrinking allowlist.

Measures git blob sizes (git ls-files -s + git cat-file --batch-check) so Windows and Linux agree.
Flags:
  (none)       verify tracked files under docs/proof against tools/proof-size-allowlist.txt and BASELINE
  --generate   write tools/proof-size-allowlist.txt from current blobs over the limit (refuses growth/new entries)
  --report     print counts above 1 MiB and 256 KiB, and script status for each folder under docs/proof
  --self-test  exercise the clean case and every exit-1 case in a temporary git repository
"""
from __future__ import annotations

from pathlib import Path
import re
import subprocess
import sys
import tempfile

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
LIMIT_BYTES = 1_048_576
REPORT_WARN_BYTES = 262_144
ALLOWLIST_REL = "tools/proof-size-allowlist.txt"
PROOF_PREFIX = "docs/proof"
SCRIPT_EXTS = frozenset({".py", ".sh", ".mjs", ".ps1", ".cs"})
SCRIPT_REF_RE = re.compile(r"([A-Za-z0-9_./\\-]+\.(?:py|sh|mjs|ps1|cs))(?![A-Za-z0-9_])")

# Frozen baseline measured at commit 1a2cfc284631de776d1a6c4a921bbd90ce471355 (28 files > 1,048,576 bytes).
# This table may never grow or have entries added.
BASELINE: dict[str, int] = {
    "docs/proof/m12b2-views/screens.png": 1140687,
    "docs/proof/ring-windows/calibration-ruling-170/run-1/tmp-tests/library-9815a35df9724bd797a4ad2c044046fb/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-1/tmp-tests/library-9be65040ad39422b861d94a6b9abcbc6/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-1/tmp-tests/library-b42f63f05c98407f927281624d217d2f/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-2/tmp-tests/library-9815a35df9724bd797a4ad2c044046fb/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-2/tmp-tests/library-9be65040ad39422b861d94a6b9abcbc6/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-2/tmp-tests/library-9efbee84afa74be882a198a3170b0233/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-2/tmp-tests/library-b42f63f05c98407f927281624d217d2f/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-3/tmp-tests/library-9815a35df9724bd797a4ad2c044046fb/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-3/tmp-tests/library-9be65040ad39422b861d94a6b9abcbc6/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-3/tmp-tests/library-9efbee84afa74be882a198a3170b0233/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-3/tmp-tests/library-b42f63f05c98407f927281624d217d2f/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration-ruling-170/run-3/tmp-tests/library-c2b1bfed760b4ab3bcbb027b2c1fb585/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration/run-1/tmp-tests/library-9be65040ad39422b861d94a6b9abcbc6/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/calibration/run-1/tmp-tests/library-b42f63f05c98407f927281624d217d2f/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/ring-windows/run-1/tmp-tests/library-b42f63f05c98407f927281624d217d2f/0000000000000000000000000000000000000000000000000000000000000000.foil": 1048577,
    "docs/proof/vlm-tip-study/repaired-1.1.0.csv": 1572046,
    "docs/proof/win-gpu-b2/attempt-4-success/saxpy.bin": 1092984,
    "docs/proof/win-naca/l6-inputs/constant/polyMesh/faces": 1467225,
    "docs/proof/win-naca/l6-inputs/constant/polyMesh/points": 1270519,
    "docs/proof/win-naca/l6-results/log.simpleFoam": 4971225,
    "docs/proof/win-naca/l6-results/postProcessing/forceCoeffs1/0/coefficient.dat": 1918009,
    "docs/proof/win-naca/l6-results/postProcessing/solverInfo1/0/solverInfo.dat": 1728070,
    "docs/proof/win-naca/sources/n0012familyII.3.p2dfmt.gz": 13026423,
    "docs/proof/win-naca/sources/publisher-n0012_225-65.su2": 1253807,
    "docs/proof/win-naca/su2-inputs/tmr-familyII-L6.su2": 1063271,
    "docs/proof/win-naca/su2-results/history.csv": 7240362,
    "docs/proof/win-naca/su2-results/log.SU2_CFD": 3045192,
}


def tracked_blob_sizes(root: Path, pathspec: str = PROOF_PREFIX) -> dict[str, int]:
    ls = subprocess.run(
        ["git", "ls-files", "-s", "-z", "--", pathspec],
        cwd=root,
        capture_output=True,
        check=True,
    )
    entries: list[tuple[str, str]] = []
    for raw in ls.stdout.split(b"\x00"):
        if not raw:
            continue
        meta_b, path_b = raw.split(b"\t", 1)
        meta = meta_b.decode("ascii").split()
        # Keep the last stage entry only if unmerged; regular tracked files are stage 0.
        if len(meta) >= 3 and meta[0] != "160000":
            entries.append((meta[1], path_b.decode("utf-8", errors="surrogateescape")))
    if not entries:
        return {}
    batch = subprocess.run(
        ["git", "cat-file", "--batch-check"],
        cwd=root,
        input=("\n".join(sha for sha, _ in entries) + "\n").encode("ascii"),
        capture_output=True,
        check=True,
    )
    lines = batch.stdout.decode("ascii").splitlines()
    if len(lines) != len(entries):
        raise RuntimeError(f"cat-file returned {len(lines)} lines for {len(entries)} entries")
    sizes: dict[str, int] = {}
    for line, (_, path) in zip(lines, entries):
        parts = line.split()
        if len(parts) < 3 or parts[1] == "missing":
            raise RuntimeError(f"git cat-file missing blob for {path}: {line}")
        sizes[path] = int(parts[2])
    return sizes


def tracked_all_files(root: Path) -> list[str]:
    ls = subprocess.run(["git", "ls-files", "-z"], cwd=root, capture_output=True, check=True)
    return [raw.decode("utf-8", errors="surrogateescape") for raw in ls.stdout.split(b"\x00") if raw]


def load_allowlist(path: Path) -> tuple[dict[str, int], list[str]]:
    errors: list[str] = []
    entries: dict[str, int] = {}
    if not path.is_file():
        return {}, [f"PROOF-SIZE allowlist missing: {path.as_posix()} (remedy: run --generate)"]
    for lineno, raw in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        rel, sep, size_text = line.rpartition("\t")
        if not sep:
            errors.append(f"PROOF-SIZE allowlist:{lineno}: expected '<path>\\t<bytes>', got {line!r}")
            continue
        try:
            size = int(size_text.strip())
        except ValueError:
            errors.append(f"PROOF-SIZE allowlist:{lineno}: invalid byte count {size_text!r}")
            continue
        if rel in entries:
            errors.append(f"PROOF-SIZE allowlist:{lineno}: duplicate entry {rel}")
            continue
        entries[rel] = size
    return entries, errors


def check_sizes(
    root: Path,
    baseline: dict[str, int] = BASELINE,
    limit: int = LIMIT_BYTES,
    allowlist_path: Path | None = None,
) -> tuple[int, list[str]]:
    if allowlist_path is None:
        allowlist_path = root / ALLOWLIST_REL
    allowlist, errors = load_allowlist(allowlist_path)
    sizes = tracked_blob_sizes(root)

    for rel, allowed in sorted(allowlist.items()):
        if rel not in baseline:
            errors.append(f"PROOF-SIZE allowlist entry not in BASELINE: {rel} ({allowed} bytes)")
        elif allowed > baseline[rel]:
            errors.append(
                f"PROOF-SIZE allowlist entry grew above BASELINE: {rel} ({allowed} > {baseline[rel]} bytes)"
            )

    for rel, actual in sorted(sizes.items()):
        if actual <= limit:
            continue
        if rel not in allowlist:
            errors.append(
                f"PROOF-SIZE unlisted file over {limit} bytes: {rel} ({actual} bytes)"
            )
        elif actual > allowlist[rel]:
            errors.append(
                f"PROOF-SIZE listed file grew: {rel} ({actual} > {allowlist[rel]} bytes)"
            )

    for rel, allowed in sorted(allowlist.items()):
        if rel not in sizes:
            errors.append(f"PROOF-SIZE listed file gone: {rel} ({allowed} bytes; run --generate)")
        elif sizes[rel] <= limit:
            errors.append(
                f"PROOF-SIZE listed file now at/under {limit} bytes: {rel} ({sizes[rel]} bytes; run --generate)"
            )

    if errors:
        return 1, errors
    over = sum(1 for sz in sizes.values() if sz > limit)
    return 0, [f"proof size ok: {over} allowlisted file(s) over {limit} bytes ({len(sizes)} tracked under {PROOF_PREFIX})"]


def generate_allowlist(
    root: Path,
    baseline: dict[str, int] = BASELINE,
    limit: int = LIMIT_BYTES,
    allowlist_path: Path | None = None,
) -> tuple[int, list[str]]:
    if allowlist_path is None:
        allowlist_path = root / ALLOWLIST_REL
    sizes = tracked_blob_sizes(root)
    over = [(rel, sz) for rel, sz in sorted(sizes.items()) if sz > limit]
    refusals: list[str] = []
    for rel, sz in over:
        if rel not in baseline:
            refusals.append(f"PROOF-SIZE --generate refused: not in BASELINE: {rel} ({sz} bytes)")
        elif sz > baseline[rel]:
            refusals.append(
                f"PROOF-SIZE --generate refused: grew above BASELINE: {rel} ({sz} > {baseline[rel]} bytes)"
            )
    if refusals:
        return 1, refusals
    lines = [
        "# Generated by tools/check-proof-size.py --generate (FR-234, Ruling 376 D7).",
        f"# Limit: {limit} bytes (git blob size). Format: <path>\\t<bytes>. This list may only shrink.",
    ]
    lines.extend(f"{rel}\t{sz}" for rel, sz in over)
    allowlist_path.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return 0, [f"wrote {allowlist_path.relative_to(root).as_posix()}: {len(over)} entries"]


def report(root: Path, limit: int = LIMIT_BYTES, warn: int = REPORT_WARN_BYTES) -> list[str]:
    sizes = tracked_blob_sizes(root)
    all_files = tracked_all_files(root)
    tracked_scripts = [p for p in all_files if Path(p).suffix.lower() in SCRIPT_EXTS]

    over_1m = sum(1 for sz in sizes.values() if sz > limit)
    over_256k = sum(1 for sz in sizes.values() if sz > warn)
    lines = [
        f"proof size report (git blob sizes under {PROOF_PREFIX}):",
        f"  above 1 MiB ({limit} bytes): {over_1m}",
        f"  above 256 KiB ({warn} bytes): {over_256k}",
        "  note: folder status shows that a script exists or is named, not that it reproduces the capture.",
    ]

    folders: dict[str, list[str]] = {}
    prefix = PROOF_PREFIX + "/"
    for rel in sorted(sizes):
        if not rel.startswith(prefix):
            continue
        rest = rel[len(prefix):]
        if "/" not in rest:
            continue
        folder = rest.split("/", 1)[0]
        folders.setdefault(folder, []).append(rel)

    for folder in sorted(folders):
        files = folders[folder]
        folder_prefix = f"{PROOF_PREFIX}/{folder}/"
        if any(Path(p).suffix.lower() in SCRIPT_EXTS for p in files):
            status = "script present"
        else:
            other_scripts = [s for s in tracked_scripts if not s.startswith(folder_prefix)]
            named = False
            for p in files:
                if Path(p).suffix.lower() != ".md":
                    continue
                full = root / p
                if not full.is_file():
                    continue
                text = full.read_text(encoding="utf-8", errors="replace")
                for match in SCRIPT_REF_RE.finditer(text):
                    tok = match.group(1).replace("\\", "/")
                    while tok.startswith("./"):
                        tok = tok[2:]
                    while tok.startswith("../"):
                        tok = tok[3:]
                    if not tok:
                        continue
                    if any(s == tok or s.endswith("/" + tok) for s in other_scripts):
                        named = True
                        break
                if named:
                    break
            status = "script named" if named else "none found"
        lines.append(f"  {folder}: {status}")
    return lines


def _git(cwd: Path, *args: str) -> None:
    subprocess.run(["git", *args], cwd=cwd, check=True, capture_output=True)


def self_test() -> int:
    limit = 100
    with tempfile.TemporaryDirectory(prefix="proof-size-selftest-") as tmp:
        repo = Path(tmp)
        (repo / "tools").mkdir(parents=True)
        (repo / "docs" / "proof").mkdir(parents=True)
        _git(repo, "init", "-q")
        _git(repo, "config", "core.autocrlf", "false")
        _git(repo, "config", "user.email", "test@example.invalid")
        _git(repo, "config", "user.name", "Test")

        base_file = "docs/proof/a.bin"
        ok_edge = "docs/proof/edge.bin"
        (repo / base_file).write_bytes(b"x" * 120)
        (repo / ok_edge).write_bytes(b"y" * limit)
        _git(repo, "add", ".")
        _git(repo, "commit", "-q", "-m", "init")

        baseline = {base_file: 120}
        allow = repo / ALLOWLIST_REL

        # Clean case via --generate + check
        rc, msgs = generate_allowlist(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 0, msgs
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 0, msgs

        # Case 1: unlisted file over limit
        extra = "docs/proof/new.bin"
        (repo / extra).write_bytes(b"z" * 101)
        _git(repo, "add", extra)
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any(extra in m and "unlisted" in m for m in msgs), msgs
        # --generate must refuse entry not in BASELINE
        rc, msgs = generate_allowlist(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any(extra in m and "not in BASELINE" in m for m in msgs), msgs
        _git(repo, "rm", "-f", "-q", extra)

        # Case 2: listed file grew (both allowlist < baseline and file > baseline)
        allow.write_text(f"{base_file}\t110\n", encoding="utf-8", newline="\n")
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("grew" in m for m in msgs), msgs
        (repo / base_file).write_bytes(b"x" * 130)
        _git(repo, "add", base_file)
        rc, msgs = generate_allowlist(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("grew above BASELINE" in m for m in msgs), msgs
        (repo / base_file).write_bytes(b"x" * 120)
        _git(repo, "add", base_file)

        # Case 3: allowlist entry not in BASELINE
        allow.write_text(f"{base_file}\t120\ndocs/proof/rogue.bin\t200\n", encoding="utf-8", newline="\n")
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("not in BASELINE" in m and "rogue.bin" in m for m in msgs), msgs

        # Case 4: allowlist entry has more bytes than BASELINE
        allow.write_text(f"{base_file}\t125\n", encoding="utf-8", newline="\n")
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("above BASELINE" in m for m in msgs), msgs

        # Case 5: listed file gone
        allow.write_text(f"{base_file}\t120\n", encoding="utf-8", newline="\n")
        _git(repo, "rm", "-f", "-q", base_file)
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("gone" in m and "--generate" in m for m in msgs), msgs

        # Case 6: listed file now under/at limit
        (repo / base_file).write_bytes(b"x" * limit)
        _git(repo, "add", base_file)
        rc, msgs = check_sizes(repo, baseline=baseline, limit=limit, allowlist_path=allow)
        assert rc == 1 and any("under" in m and "--generate" in m for m in msgs), msgs

    print("check-proof-size self-test ok: clean and all 7 refusal cases passed", flush=True)
    return 0


def main(argv: list[str] | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if args == ["--self-test"]:
        return self_test()
    if args == ["--generate"]:
        rc, msgs = generate_allowlist(ROOT)
        for msg in msgs:
            print(msg, flush=True)
        return rc
    if args == ["--report"]:
        for line in report(ROOT):
            print(line, flush=True)
        return 0
    if args:
        print(f"usage: {Path(__file__).name} [--generate|--report|--self-test]", file=sys.stderr)
        return 2
    rc, msgs = check_sizes(ROOT)
    for msg in msgs:
        print(msg, flush=True)
    return rc


if __name__ == "__main__":
    sys.exit(main())
