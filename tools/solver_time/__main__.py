"""Run from the repository root in the dedicated WSL guest with python3 -m tools.solver_time."""
import argparse
import json
import os
import sys
from pathlib import Path

from . import campaign, machine


def main():
    if os.name == "nt":
        from .windows import forward
        return forward()
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("probe", "pilot", "calibrate"))
    parser.add_argument("--out", type=Path, help="New Linux directory for cases and JSON. Probe takes a new JSON file.")
    parser.add_argument("--cells", type=int, choices=machine.SIZES, nargs="+", default=machine.SIZES)
    parser.add_argument("--routes", choices=machine.ROUTES, nargs="+",
                        help="Default is all available routes. Native OpenFOAM always runs as reference.")
    parser.add_argument("--lease-dir", type=Path,
                        default=Path(os.getenv("CFDW_LEASE_DIR", ".tmp-cfd")),
                        help="Use the same directory for all trees and for the join guard.")
    args = parser.parse_args()
    if args.action == "probe":
        device = machine.probe()
        if args.out:
            with args.out.open("x", encoding="utf8", newline="\n") as output:
                json.dump(device, output, indent=2)
                output.write("\n")
        print(json.dumps(device, indent=2))
        return 0
    if args.out is None:
        parser.error("--out is required to retain measurements")
    if args.routes and len(args.routes) != len(set(args.routes)):
        parser.error("specify each route once")
    return 0 if campaign.run(args.out, args.lease_dir, args.cells, args.routes, args.action == "pilot") else 1


try:
    sys.exit(main())
except (ValueError, RuntimeError, OSError) as error:
    sys.exit(f"Calibration stopped: {error}")
except KeyboardInterrupt:
    sys.exit(130)
