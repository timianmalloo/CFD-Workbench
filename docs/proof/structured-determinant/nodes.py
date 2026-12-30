"""nodes.py <polyMesh> <polyMesh>: do two meshes have the same nodes, faces, owners, neighbours and patches (nodes.sh)?

The mesher writes every coordinate in its shortest form that reads back to the same double, so equal text is an equal number, bit for bit.
"""
import hashlib
import itertools
import math
import pathlib
import sys


def rows(path: pathlib.Path):
    """The list's rows: what stands between the line '(' and the line ')'."""
    with path.open(encoding="ascii") as lines:
        for line in lines:
            if line == "(\n":
                break
        for line in lines:
            if line == ")\n":
                return
            yield line


def main(first: str, second: str) -> int:
    a, b = pathlib.Path(first), pathlib.Path(second)
    differ = 0
    for name in ("points", "faces", "owner", "neighbour", "boundary"):
        hashes = []
        for mesh in (a, b):
            with (mesh / name).open("rb") as file:
                hashes.append(hashlib.file_digest(file, "sha256").hexdigest())
        if hashes[0] == hashes[1]:
            print(f"{name}: {sum(1 for _ in rows(a / name))} rows, the same bytes (SHA-256 {hashes[0]})")
            continue
        differ += 1
        count = [0, 0]
        changed, furthest = 0, (0.0, "", "")
        for one, other in itertools.zip_longest(rows(a / name), rows(b / name)):
            count[0] += one is not None
            count[1] += other is not None
            if one == other:
                continue
            changed += 1
            if name == "points" and one is not None and other is not None:
                distance = math.dist(*([float(v) for v in row.strip("()\n").split()] for row in (one, other)))
                furthest = max(furthest, (distance, one.strip(), other.strip()))
        print(f"{name}: {count[0]} and {count[1]} rows, {changed} differ" + (f"; the furthest {furthest[0]:.3e} m, {furthest[1]} to {furthest[2]}" if name == "points" else ""))
    print("the same mesh" if differ == 0 else "NOT the same mesh")
    return 0 if differ == 0 else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1], sys.argv[2]))
