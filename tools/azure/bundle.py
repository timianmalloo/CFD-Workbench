"""Makes the solver bundle that a burst setup uploads: the packages of OpenFOAM v2512 with what they need, the node program, and one manifest with the hash of each.

    py -3.15 tools/azure/bundle.py lock             writes bundle.lock.json from the package lists of the publishers (a change of it is read like code)
    py -3.15 tools/azure/bundle.py make FOLDER      makes the bundle in a new folder: each package must have the size and the hash of the lock

It talks to the publishers of Ubuntu and OpenFOAM only, never to Azure. The base is the package list of Ubuntu's own server image for clouds; what stands in it is not in the bundle.
"""
from __future__ import annotations

import gzip
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.request
from dataclasses import dataclass, field
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LOCK = HERE / "bundle.lock.json"
INSTALL = "install.sh"
UBUNTU, OPENFOAM = "https://archive.ubuntu.com/ubuntu/", "https://dl.openfoam.com/repos/deb/"
LISTS = [(UBUNTU, f"dists/{suite}/{part}/binary-amd64/Packages.gz") for suite in ("noble", "noble-updates", "noble-security") for part in ("main", "universe")] + [(OPENFOAM, "dists/noble/main/binary-amd64/Packages.gz")]
IMAGE = "https://cloud-images.ubuntu.com/releases/24.04/release/ubuntu-24.04-server-cloudimg-amd64.manifest"
WANTED = ["openfoam2512", "openfoam2512-common", "time"]
# The product's own pin of this package (RouteCatalogue.cs, openfoam2512-deb).
PINNED = {"openfoam2512": ("2512.0-2", "c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed")}


def fetch(url: str) -> bytes:
    if not url.startswith("https://"):
        raise SystemExit("Only https addresses are read.")
    with urllib.request.urlopen(url, timeout=300) as reply:
        return reply.read()


# -- versions and needs of Debian packages ------------------------------------------------------------------------------------------------------------------------


def _order(c: str) -> int:
    return -1 if c == "~" else 0 if c == "" else ord(c) if c.isalpha() else ord(c) + 256


def _compare_part(a: str, b: str) -> int:
    while a or b:
        x, y = re.match(r"\D*", a).group(0), re.match(r"\D*", b).group(0)   # type: ignore[union-attr]
        for i in range(max(len(x), len(y))):
            p, q = _order(x[i:i + 1]), _order(y[i:i + 1])
            if p != q:
                return -1 if p < q else 1
        a, b = a[len(x):], b[len(y):]
        m, n = re.match(r"\d*", a).group(0), re.match(r"\d*", b).group(0)   # type: ignore[union-attr]
        if int(m or 0) != int(n or 0):
            return -1 if int(m or 0) < int(n or 0) else 1
        a, b = a[len(m):], b[len(n):]
    return 0


def compare(a: str, b: str) -> int:
    """As `dpkg --compare-versions`: epoch, then the version, then the revision."""
    def split(v: str) -> tuple[int, str, str]:
        epoch, _, rest = v.rpartition(":")
        version, _, revision = rest.rpartition("-") if "-" in rest else (rest, "", "")
        return int(epoch or 0), version, revision
    x, y = split(a), split(b)
    return (x[0] > y[0]) - (x[0] < y[0]) or _compare_part(x[1], y[1]) or _compare_part(x[2], y[2])


def holds(version: str, sign: str, bound: str) -> bool:
    c = compare(version, bound)
    return {">=": c >= 0, "<=": c <= 0, "=": c == 0, ">>": c > 0, "<<": c < 0}[sign]


@dataclass
class Package:
    name: str
    version: str
    url: str
    size: int
    sha256: str
    needs: list[list[tuple[str, str, str]]] = field(default_factory=list)
    provides: list[tuple[str, str]] = field(default_factory=list)


def needs(text: str) -> list[list[tuple[str, str, str]]]:
    """`a (>= 1) | b, c` as [[(a, >=, 1), (b, '', '')], [(c, '', '')]]."""
    found = []
    for group in filter(None, (g.strip() for g in text.split(","))):
        one = []
        for word in group.split("|"):
            m = re.match(r"\s*([a-z0-9.+-]+)(?::\w+)?\s*(?:\(\s*(>=|<=|=|>>|<<)\s*(\S+?)\s*\))?", word)
            if m is None:
                raise SystemExit("A need that cannot be read: " + word)
            one.append((m.group(1), m.group(2) or "", m.group(3) or ""))
        found.append(one)
    return found


def read_list(base: str, text: str) -> list[Package]:
    packages = []
    for block in text.split("\n\n"):
        row = dict(re.findall(r"^([\w-]+): (.*)$", block, re.MULTILINE))
        if "Package" not in row or row.get("Architecture") not in ("amd64", "all"):
            continue
        packages.append(Package(row["Package"], row["Version"], base + row["Filename"], int(row["Size"]), row["SHA256"], needs(", ".join(filter(None, (row.get("Pre-Depends"), row.get("Depends"))))),
                                [(n, v) for one in needs(row.get("Provides", "")) for n, _, v in one]))
    return packages


def close(wanted: list[str], packages: list[Package], base: dict[str, str]) -> list[Package]:
    """The wanted packages and all that they need and the base lacks. Fails when a need has no answer, so a bundle that cannot be installed is never made."""
    newest: dict[str, Package] = {}
    for p in packages:
        if p.name not in newest or compare(p.version, newest[p.name].version) > 0:
            newest[p.name] = p
    givers: dict[str, list[tuple[Package, str]]] = {}
    for p in newest.values():
        for name, version in p.provides:
            givers.setdefault(name, []).append((p, version))
    chosen: dict[str, Package] = {}

    def met(name: str, sign: str, bound: str) -> bool:
        have = base.get(name) or (chosen[name].version if name in chosen else None)
        if have is not None and (not sign or holds(have, sign, bound)):
            return True
        return any((p.name in chosen or p.name in base) and (not sign or (v != "" and holds(v, sign, bound))) for p, v in givers.get(name, []))

    def add(name: str) -> None:
        todo = [newest[name]]
        while todo:
            p = todo.pop()
            if p.name in chosen:
                continue
            chosen[p.name] = p
            for group in p.needs:
                if any(met(*one) for one in group):
                    continue
                for n, sign, bound in group:
                    fits = [newest[n]] if n in newest and (not sign or holds(newest[n].version, sign, bound)) and n not in base else [g for g, v in givers.get(n, []) if not sign or (v and holds(v, sign, bound))]
                    if fits:
                        todo.append(sorted(fits, key=lambda g: g.name)[0])
                        break
                else:
                    raise SystemExit(f"{p.name} needs {group}, and neither the image nor the lists have it.")

    for name in wanted:
        if name not in base:
            add(name)
    # Once more over the whole: each need of each package, by what is chosen in the end.
    for p in chosen.values():
        for group in p.needs:
            if not any(met(*one) for one in group):
                raise SystemExit(f"{p.name} needs {group}, and the bundle does not meet it.")
    return sorted(chosen.values(), key=lambda p: p.name)


def read_image(text: str) -> dict[str, str]:
    return {name.split(":")[0]: version for name, version in (line.split("\t")[:2] for line in text.splitlines() if "\t" in line)}


# -- the two commands -----------------------------------------------------------------------------------------------------------------------------------------------


def lock() -> int:
    packages = [p for base, path in LISTS for p in read_list(base, gzip.decompress(fetch(base + path)).decode("utf-8"))]
    chosen = close(WANTED, packages, read_image(fetch(IMAGE).decode("utf-8")))
    for p in chosen:
        if p.name in PINNED and (p.version, p.sha256) != PINNED[p.name]:
            raise SystemExit(f"{p.name} is not the one that the product pins.")
    rows = [{"name": p.name, "version": p.version, "url": p.url, "bytes": p.size, "sha256": p.sha256} for p in chosen]
    LOCK.write_text(json.dumps({"image": "Ubuntu 24.04 server, amd64", "packages": rows}, indent=1) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(rows)} packages, {sum(p.size for p in chosen) / 1e6:.1f} MB")
    return 0


def file_name(url: str) -> str:
    return Path(url).name.replace("%", "_")


def locked() -> dict[str, str]:
    """The files of the packages and their hashes, as the committed lock gives them, and the install script of this commit."""
    packages = {file_name(row["url"]): row["sha256"] for row in json.loads(LOCK.read_text(encoding="utf-8"))["packages"]}
    return packages | {INSTALL: hashlib.sha256((HERE / INSTALL).read_bytes()).hexdigest()}


def from_ubuntu(packages: list[str], folder: Path) -> None:
    """With apt, the client of Ubuntu's archive, which checks the archive's signature too. On Windows it runs in the Ubuntu of WSL; it changes nothing there (apt_fetch.sh)."""
    def linux(path: Path) -> str:
        return f"/mnt/{path.drive[0].lower()}{path.as_posix()[2:]}" if path.drive else str(path)
    if packages:
        start = ["wsl.exe", "-d", "Ubuntu-24.04", "-e"] if sys.platform == "win32" else []
        done = subprocess.run([*start, "/bin/sh", linux(HERE / "apt_fetch.sh"), linux(folder.resolve()), *packages], capture_output=True, text=True, encoding="utf-8", errors="replace", check=False)
        if done.returncode != 0:
            # Its words can name this computer or a proxy, so only the kinds of trouble that are known here are said.
            known = [k for k in ("Unable to locate package", "was not found", "Failed to fetch", "NO_PUBKEY", "Temporary failure resolving", "Could not connect", "No space left") if k in done.stdout + done.stderr]
            raise SystemExit(f"apt did not bring the packages (exit {done.returncode}): {', '.join(known) or 'a kind of trouble that is not known here'}.")


def make(folder: Path, program: Path | None = None) -> int:
    if folder.exists() and any(folder.iterdir()):
        raise SystemExit("The folder must be new.")
    folder.mkdir(parents=True, exist_ok=True)
    rows = json.loads(LOCK.read_text(encoding="utf-8"))["packages"]
    with tempfile.TemporaryDirectory(dir=folder.parent) as name:
        came = Path(name)
        for i, row in enumerate(r for r in rows if not r["url"].startswith(UBUNTU)):
            (came / f"{i}.deb").write_bytes(fetch(row["url"]))
        from_ubuntu([f"{r['name']}={r['version']}" for r in rows if r["url"].startswith(UBUNTU)], came)
        by_hash = {hashlib.sha256(p.read_bytes()).hexdigest(): p for p in came.glob("*.deb")}
        for row in rows:
            path = by_hash.get(row["sha256"])
            if path is None or path.stat().st_size != row["bytes"]:
                raise SystemExit(f"{row['name']} is not the package of the lock.")
            shutil.copyfile(path, folder / file_name(row["url"]))
    if program is None:
        subprocess.run(["dotnet", "publish", str(ROOT / "src" / "CfdWorkbench.Node"), "-c", "Release", "-r", "linux-x64", "--self-contained", "-o", str(folder / "node"), "--nologo", "-v", "q"], check=True)
        for extra in (folder / "node").glob("*.pdb"):
            extra.unlink()   # they hold paths of this computer
    else:
        shutil.copytree(program, folder / "node")
    shutil.copyfile(HERE / INSTALL, folder / INSTALL)
    print(f"digest of the manifest: {seal(folder)}")
    return 0


def seal(folder: Path) -> str:
    """Writes the manifest in the form that `sha256sum --check` reads, and gives its own hash."""
    lines = []
    for path in sorted(p for p in folder.rglob("*") if p.is_file()):
        with path.open("rb") as file:
            lines.append(hashlib.file_digest(file, "sha256").hexdigest() + "  " + path.relative_to(folder).as_posix() + "\n")
    text = "".join(lines).encode("utf-8")
    (folder / "manifest.sha256").write_bytes(text)
    return hashlib.sha256(text).hexdigest()


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")   # type: ignore[union-attr]
    if sys.argv[1:] == ["lock"]:
        sys.exit(lock())
    if len(sys.argv) == 3 and sys.argv[1] == "make":
        sys.exit(make(Path(sys.argv[2])))
    print(__doc__)
    sys.exit(2)
