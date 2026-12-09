#!/usr/bin/env python3
"""Assemble an already-built desktop output; does not build, sign or alter trust."""
from __future__ import annotations

import argparse
import json
import pathlib
import shutil
import sys

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--build-dir", type=pathlib.Path, required=True)
    parser.add_argument("--output-dir", type=pathlib.Path, required=True)
    options = parser.parse_args()
    source = options.build_dir.resolve(strict=True)
    output = options.output_dir.resolve()
    if output.exists() and any(output.iterdir()):
        parser.error("output directory must be empty; no existing package is overwritten")
    if not (source / "CfdWorkbench.Desktop.dll").is_file():
        parser.error("desktop assembly is absent from build directory")
    bundle = output / "CFD Workbench Windows"
    shutil.copytree(source, bundle, symlinks=False)
    if not (bundle / "CfdWorkbench.Desktop.exe").is_file():
        parser.error("Windows executable is absent from build directory")
    print(json.dumps({"bundle": str(bundle), "signed": False,
                      "runtime": "self-contained" if (source / "coreclr.dll").is_file() else "framework-dependent"}))


if __name__ == "__main__":
    main()
