using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// Pure deterministic SU2 v8.5.0 configuration emitter (docs/design/cfd-run-pipeline.md §4.3).
/// Enforces capability pre-check before emission (refuses free-surface or cavitation with CFD-UNSUPPORTED-PHYSICS),
/// emits LF-only invariant-culture G17 numbers, zero '#' directives/macros, and zero user strings.
/// </summary>
public static class Su2CaseEmitter
{
    public const string RestartFileName = "restart_flow.dat";

    public static IReadOnlyDictionary<string, string> EmitConfigFiles(TypedCaseModel model, bool restartSol = false)
    {
        RequireWing(model);
        model.ValidateInputs();

        var cap = model.CheckCapability(BackendCapability.Su2V850);
        if (!cap.Supported)
            throw new ContractError("CFD-UNSUPPORTED-PHYSICS", cap.Reason!);
        if (model.WallTreatment == WallTreatmentKind.SpaldingAllYPlus)
            throw new ContractError("CFD-UNSUPPORTED-BC", "SU2 cases do not emit OpenFOAM nutUSpaldingWallFunction boundary conditions.");

        var uInf = model.InflowVelocity();
        double mu = model.Water.Rho * model.Water.Nu;
        Guard.Require(double.IsFinite(mu) && mu > 0 && model.ForceReferenceArea > 0, "CFD-CASE-NONFINITE");

        // docs/proof/su2-wing-run/wing.cfg.in. Take the whole sample before any convergence check.
        string cfg = string.Create(CultureInfo.InvariantCulture, $"""
            SOLVER= INC_RANS
            MATH_PROBLEM= DIRECT
            RESTART_SOL= {(restartSol ? "YES" : "NO")}
            RESTART_FILENAME= {RestartFileName}
            TIME_DOMAIN= NO
            KIND_TURB_MODEL= SA
            SA_OPTIONS= NONE
            KIND_TRANS_MODEL= NONE
            FREESTREAM_NU_FACTOR= {F(model.ViscosityRatio)}
            INC_DENSITY_MODEL= CONSTANT
            INC_ENERGY_EQUATION= NO
            INC_DENSITY_INIT= {F(model.Water.Rho)}
            INC_VELOCITY_INIT= ( {F(uInf.X)}, {F(uInf.Y)}, {F(uInf.Z)} )
            INC_NONDIM= INITIAL_VALUES
            VISCOSITY_MODEL= CONSTANT_VISCOSITY
            MU_CONSTANT= {F(mu)}
            REF_ORIGIN_MOMENT_X= 0
            REF_ORIGIN_MOMENT_Y= 0
            REF_ORIGIN_MOMENT_Z= 0
            REF_LENGTH= {F(model.Reference.CRef)}
            REF_AREA= {F(model.ForceReferenceArea)}
            MESH_FILENAME= wing.su2
            MESH_FORMAT= SU2
            MARKER_HEATFLUX= ( wing, 0.0 )
            MARKER_FAR= ( farfield )
            MARKER_SYM= ( symmetry )
            MARKER_MONITORING= ( wing )
            NUM_METHOD_GRAD= WEIGHTED_LEAST_SQUARES
            CONV_NUM_METHOD_FLOW= FDS
            MUSCL_FLOW= YES
            SLOPE_LIMITER_FLOW= VENKATAKRISHNAN
            TIME_DISCRE_FLOW= EULER_IMPLICIT
            CONV_NUM_METHOD_TURB= SCALAR_UPWIND
            MUSCL_TURB= NO
            TIME_DISCRE_TURB= EULER_IMPLICIT
            LINEAR_SOLVER= FGMRES
            LINEAR_SOLVER_PREC= ILU
            MGLEVEL= 0
            CFL_NUMBER= 1.0
            CFL_ADAPT= NO
            ITER= {model.MaxIterations}
            CONV_STARTITER= {model.MaxIterations + 1L}
            CONV_FILENAME= history
            TABULAR_FORMAT= CSV
            HISTORY_OUTPUT= ( ITER, RMS_RES, AERO_COEFF, ITER_TIME )
            HISTORY_WRT_FREQ_INNER= 1
            SCREEN_OUTPUT= ( INNER_ITER, RMS_PRESSURE )
            WRT_PERFORMANCE= YES
            OUTPUT_FILES= ( RESTART )
            OUTPUT_WRT_FREQ= {model.MaxIterations}

            """);

        return new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["case.cfg"] = cfg.ReplaceLineEndings("\n"),
            ["cfdw-manifest.json"] = "[\n  \"case.cfg\"\n]\n"
        };
    }

    public static void RequireWing(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.Section is not null || model.EffectiveMesh.Mesher == MeshGenerator.SectionCGrid)
            throw new ContractError("CFD-BACKEND-UNSUPPORTED", "SU2 has no 2D section case here. Use OpenFOAM for a section."); // COPY-2081
        if (model.TurbulenceModel != TurbulenceModelKind.SpalartAllmaras)
            throw new ContractError("CFD-BACKEND-UNSUPPORTED", "SST has not been tested here with SU2. Use Spalart-Allmaras."); // COPY-2086
    }

    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
