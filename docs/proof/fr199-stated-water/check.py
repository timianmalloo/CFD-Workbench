"""Run the FR-199 subsets of already built Release harnesses. No provider or solver."""

import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[3]
SUITES = {
    "Core": "WingDesign_BriefCompiler_UsesTheBriefsOwnWater,Wave6_InfeasibleParameterGriller,Wave8_InfeasibleParameterGriller",
    "Analysis": "Water_OutsideTable,Provenance_WaterTableHash,WingGoalSeeker_Water,Studio_SolvePlan_WarmFreshWater,Studio_SolvePlan_IsTheWingRunsCase,Studio_SolvePlan_SpeedOverViscosity,MultiModelRigorCouncil_RealCompute",
    "Desktop": "StudioWing_Water_HumanPrompt_,StudioWing_Water_Fresh_,StudioWing_Water_OneValueStated_,StudioWing_Water_NothingStated_,StudioWing_Water_SetupFresh,StudioWing_Water_SetupWarm",
    "Cli": "WingCouncilCli_Water_",
}

failed = []
for suite, selectors in SUITES.items():
    name = f"CfdWorkbench.{suite}.Tests"
    exe = ROOT / "tests" / name / "bin" / "Release" / "net10.0" / f"{name}.exe"
    if not exe.is_file():
        print(f"NOT RUN {name} needs a Release build")
        failed.append(suite)
        continue
    args = [exe, "--harness"]
    if suite == "Desktop":
        args.append("--studio-desktop")
    print(f"{suite} CFD_TEST_ONLY={selectors}", flush=True)
    result = subprocess.run(args, cwd=ROOT, env={**os.environ, "CFD_TEST_ONLY": selectors})
    if result.returncode:
        failed.append(suite)

if failed:
    raise SystemExit("Incomplete or failed: " + ", ".join(failed))
