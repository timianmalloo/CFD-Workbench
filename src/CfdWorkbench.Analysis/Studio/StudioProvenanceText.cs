using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// UX-STU-4: a run's nine-field lineage for its contextual tooltip, so the primary labels stay short. One line per field, in a fixed order:
/// run, revision, surface, mesh, time written, solver, turbulence model, operating point, water.
/// </summary>
public static class StudioProvenanceText
{
    public static IReadOnlyList<string> Lines(FlowArtifactProvenance p)
    {
        ArgumentNullException.ThrowIfNull(p);
        // COPY-1344: the nine provenance lines.
        return
        [
            "Run " + Short(p.RunId, 8),
            "Revision " + Short(p.AcceptedId, 8),
            "Surface " + Short(p.SurfaceHash, 12),
            "Mesh " + Short(p.MeshHash, 12),
            "Written at time " + p.TimeDirectory + (p.IsInSituCheckpoint ? " (a checkpoint while solving, not the end of the run)" : ""),
            "Solver " + p.SolverVersion,
            "Turbulence model " + p.TurbulenceModel,
            string.Create(CultureInfo.InvariantCulture, $"Speed {p.SpeedMps / DisciplinePresets.KnotsToMps:0.0} kn at {p.AlphaDeg:0.00}°"),
            string.Create(CultureInfo.InvariantCulture,
                $"Water {p.WaterRhoKgPerM3:0.0} kg/m³, vapour pressure {p.WaterPvPa:0} Pa, depth {(p.DepthRefMeters is { } d ? d.ToString("0.00", CultureInfo.InvariantCulture) + " m" : "not set")}"),
        ];
    }

    public static string Text(FlowArtifactProvenance p) => string.Join("\n", Lines(p));

    private static string Short(string value, int length) => value.Length > length ? value[..length] : value;
}
