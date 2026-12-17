"""Two encodings of the same dimensionless, unit-span laminar O-grid. No external case text."""
import hashlib
from math import cos, sin, isqrt, tau

from .machine import CONTROL, ROUTES, SIZES

RE = 998.2 * 8e-6 / 0.000798
LIMIT = 5000
TRACE_STEPS = 8
CONTROL_SHA = "f3debe8b5541fb400b0719976f591781a2faa21f96ea7ae0dccca97e4a6ef854"


def grid(cells):
    if cells not in SIZES:
        raise ValueError("Unsupported re10-v1 resolution")
    rings = isqrt(cells // 2)
    n = 2 * rings
    # Identical radial grading to docs/proof/win-routes/build-su2-smoke.py.
    points = [(r * cos(a), r * sin(a)) for j in range(rings + 1)
              for r in [0.5 * 40 ** (j / rings)] for i in range(n) for a in [tau * i / n]]
    quads = []
    for j in range(rings):
        for i in range(n):
            p, q = j * n + i, j * n + (i + 1) % n
            quads.append((p, p + n, q + n, q))
    return n, points, quads


def write(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="ascii", newline="\n")


def product_home(root):
    raw = CONTROL.read_bytes().replace(b"\r\n", b"\n")
    if hashlib.sha256(raw).hexdigest() != CONTROL_SHA:
        raise ValueError("Unexpected OpenFOAM control dictionary")
    dest = root / "home/.OpenFOAM/2512/controlDict"
    dest.parent.mkdir(parents=True, exist_ok=True)
    dest.write_bytes(raw)


def foam_object(path, contents, kind="dictionary"):
    write(path, f"FoamFile\n{{ version 2.0; format ascii; class {kind}; object {path.name}; }}\n{contents}\n")


def poly_mesh(root, n, points, quads):
    """Extrude CCW quads in +z. Lower cell owns each internal face, with normal toward neighbour."""
    depth = len(points)
    mesh = root / "constant/polyMesh"

    def store(name, kind, values):
        rows = list(values)
        foam_object(mesh / name, f"{len(rows)}\n(\n" + "\n".join(rows) + "\n)", kind)

    store("points", "vectorField", (f"({x:.16g} {y:.16g} {z})" for z in (0, 1) for x, y in points))
    internal = []
    wall, outer, caps = [], [], []
    for cell, (a, b, c, d) in enumerate(quads):
        def side(u, v):
            return (u, v, v + depth, u + depth)

        # The seam at theta=0 joins cells 0 and n-1 in each ring.
        if cell % n == 0:
            internal.append((cell, cell + n - 1, side(a, b)))
        if cell % n != n - 1:
            internal.append((cell, cell + 1, side(c, d)))
        if cell + n < len(quads):
            internal.append((cell, cell + n, side(b, c)))
        else:
            outer.append((cell, side(b, c)))
        if cell < n:
            wall.append((cell, side(d, a)))
        caps.extend(((cell, (d, c, b, a)), (cell, (a + depth, b + depth, c + depth, d + depth))))
    internal.sort()
    faces = [(owner, face) for owner, _, face in internal]
    patches = []
    for name, kind, group in (("cylinder", "wall", wall), ("farfield", "patch", outer),
                              ("frontAndBack", "empty", caps)):
        patches.append(f"{name} {{ type {kind}; nFaces {len(group)}; startFace {len(faces)}; }}")
        faces.extend(group)
    store("faces", "faceList", ("4(%d %d %d %d)" % face for _, face in faces))
    store("owner", "labelList", (str(owner) for owner, _ in faces))
    store("neighbour", "labelList", (str(other) for _, other, _ in internal))
    store("boundary", "polyBoundaryMesh", patches)


def pressure(gpu, diagnostic=False):
    mat = "aijcusparse" if gpu else "aij"
    view = 'ksp_view "::ascii_info";' if diagnostic else ""
    # needPCUpdate() accepts auto or periodic. Auto follows the always-refreshed matrix.
    return f"""solver petsc;
        petsc {{
            use_petsc_residual_norm false;
            options {{ ksp_type cg; pc_type jacobi; mat_type {mat}; ksp_error_if_not_converged true; {view} }}
            caching {{ matrix always; preconditioner auto; }}
        }}
        maxIter 5000;"""


def foam(root, route, mesh, diagnostic):
    product_home(root)
    poly_mesh(root, *mesh)
    native = route == "foam-cpu"
    end = TRACE_STEPS if diagnostic else LIMIT
    solver = "solver GAMG; smoother GaussSeidel;" if native else pressure(route == "foam-gpu", diagnostic)
    plugin = "" if native else 'libs ("libpetscFoam.so");'
    foam_object(root / "constant/transportProperties", f"transportModel Newtonian; nu {1 / RE:.16g};")
    foam_object(root / "constant/turbulenceProperties", "simulationType laminar;")
    for name, kind, dims, value, far, wall in (
        ("U", "volVectorField", "0 1 -1", "(1 0 0)", "freestreamVelocity", "noSlip"),
        ("p", "volScalarField", "0 2 -2", "0", "freestreamPressure", "zeroGradient"),
    ):
        foam_object(root / "0" / name, f"""dimensions [{dims} 0 0 0 0];
internalField uniform {value};
boundaryField {{
    cylinder {{ type {wall}; }}
    farfield {{ type {far}; freestreamValue uniform {value}; value uniform {value}; }}
    frontAndBack {{ type empty; }}
}}""", kind)
    foam_object(root / "system/controlDict", f"""application simpleFoam;
{plugin}
startFrom startTime; startTime 0; stopAt endTime; endTime {end}; deltaT 1;
writeControl timeStep; writeInterval {end}; writePrecision 12; writeFormat binary;
runTimeModifiable false;
functions {{
    coefficients {{
        type forceCoeffs; libs (forces); patches (cylinder); writeControl timeStep; writeInterval 1; log no;
        rho rhoInf; rhoInf 1; liftDir (0 1 0); dragDir (1 0 0); CofR (0 0 0);
        pitchAxis (0 0 1); magUInf 1; lRef 1; Aref 1;
    }}
    residuals {{ type solverInfo; libs (utilityFunctionObjects); fields (U p); writeResidualFields no; }}
}}""")
    foam_object(root / "system/fvSchemes", """ddtSchemes { default steadyState; }
gradSchemes { default Gauss linear; }
divSchemes {
    default none;
    div(phi,U) bounded Gauss linearUpwind grad(U);
    div((nuEff*dev2(T(grad(U))))) Gauss linear;
}
laplacianSchemes { default Gauss linear corrected; }
interpolationSchemes { default linear; }
snGradSchemes { default corrected; }""")
    foam_object(root / "system/fvSolution", f"""solvers {{
    p {{ {solver} tolerance 1e-14; relTol 0.05; }}
    U {{ solver smoothSolver; smoother symGaussSeidel; tolerance 1e-14; relTol 0.1; nSweeps 1; }}
}}
SIMPLE {{
    nNonOrthogonalCorrectors 0;
    consistent yes;
    residualControl {{ U 2e-7; p 2e-7; }}
}}
relaxationFactors {{ equations {{ U 0.7; }} fields {{ p 1; }} }}""")


def su2(root, route, mesh, diagnostic):
    n, points, quads = mesh
    (root / "home").mkdir()
    with (root / "case.su2").open("w", encoding="ascii", newline="\n") as f:
        f.write(f"NDIME= 2\nNELEM= {len(quads)}\n")
        for quad in quads:
            f.write("9 %d %d %d %d\n" % quad)
        f.write(f"NPOIN= {len(points)}\n")
        for i, (x, y) in enumerate(points):
            f.write(f"{x:.16g} {y:.16g} {i}\n")
        f.write("NMARK= 2\n")
        for name, start in (("cylinder", 0), ("farfield", len(quads))):
            f.write(f"MARKER_TAG= {name}\nMARKER_ELEMS= {n}\n")
            for i in range(n):
                f.write(f"3 {start+i} {start+(i+1)%n}\n")
    cuda = "ENABLE_CUDA= YES" if route == "su2-gpu" else ""
    end = TRACE_STEPS if diagnostic else LIMIT
    write(root / "case.cfg", f"""SOLVER= INC_NAVIER_STOKES
KIND_TURB_MODEL= NONE
MATH_PROBLEM= DIRECT
RESTART_SOL= NO
{cuda}
INC_DENSITY_INIT= 1.0
INC_VELOCITY_INIT= ( 1.0, 0.0, 0.0 )
VISCOSITY_MODEL= CONSTANT_VISCOSITY
MU_CONSTANT= {1 / RE:.16g}
REF_LENGTH= 1.0
REF_AREA= 1.0
MARKER_HEATFLUX= ( cylinder, 0.0 )
MARKER_FAR= ( farfield )
MARKER_MONITORING= ( cylinder )
MARKER_PLOTTING= ( cylinder )
NUM_METHOD_GRAD= GREEN_GAUSS
CFL_NUMBER= 100.0
CFL_ADAPT= NO
ITER= {end}
MGLEVEL= 0
CONV_NUM_METHOD_FLOW= FDS
MUSCL_FLOW= YES
SLOPE_LIMITER_FLOW= NONE
TIME_DISCRE_FLOW= EULER_IMPLICIT
LINEAR_SOLVER= FGMRES
LINEAR_SOLVER_PREC= ILU
LINEAR_SOLVER_ITER= 100
CONV_RESIDUAL_MINVAL= -10
CONV_STARTITER= 30
MESH_FILENAME= case.su2
MESH_FORMAT= SU2
TABULAR_FORMAT= CSV
CONV_FILENAME= history
HISTORY_OUTPUT= (ITER, RMS_RES, AERO_COEFF, LINSOL)
SCREEN_OUTPUT= (INNER_ITER, RMS_PRESSURE, RMS_VELOCITY-X, RMS_VELOCITY-Y, LIFT, DRAG, LINSOL_ITER)
OUTPUT_WRT_FREQ= {end}
OUTPUT_FILES= (RESTART)
""")


def emit(root, route, cells, diagnostic=False):
    if route not in ROUTES:
        raise ValueError("Unregistered solver route")
    mesh = grid(cells)
    root.mkdir(mode=0o700)
    if route.startswith("foam-"):
        foam(root, route, mesh, diagnostic)
    else:
        su2(root, route, mesh, diagnostic)
