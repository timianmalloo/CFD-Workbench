using CfdWorkbench.Analysis;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Desktop.Notebook;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>FR-021: the notebook's Takeoff cell tells the truth. Registered from <c>--wave11-ai</c>.</summary>
public static class NotebookTakeoffCellTests
{
    public static void Run()
    {
        DesktopChecks.Check("NotebookTakeoffCell_NoTakeoffPoint_SaysSo_UnitsFollowAnalysisUnits", () =>
        {
            // A set with no takeoff point (glide first, so the old FirstOrDefault fallback would show 15.0 kn) and an SI preference.
            var noTakeoff = new[] { Point("glide", 15.0), Point("steep_drop", 24.0) };
            Require(NotebookWorkspaceView.TakeoffCell(noTakeoff, Units.Metric) == "No takeoff point",
                $"no takeoff point read '{NotebookWorkspaceView.TakeoffCell(noTakeoff, Units.Metric)}'");
            var withTakeoff = new[] { Point("glide", 15.0), Point("takeoff", 10.8) };
            // Legacy Units-only overload preserves ScientificLegacy (m/s in Metric, kn in Imperial).
            Require(NotebookWorkspaceView.TakeoffCell(withTakeoff, Units.Metric) == "5.6 m/s",
                $"SI takeoff read '{NotebookWorkspaceView.TakeoffCell(withTakeoff, Units.Metric)}'");
            Require(NotebookWorkspaceView.TakeoffCell(withTakeoff, Units.Imperial) == "10.8 kn",
                $"imperial takeoff read '{NotebookWorkspaceView.TakeoffCell(withTakeoff, Units.Imperial)}'");

            // Wave 6 UnitPreferences overload: RiderDefault uses universal kn in both Metric and Imperial; ScientificLegacy uses m/s in Metric.
            Require(NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.RiderDefault(Units.Metric)) == "10.8 kn",
                $"RiderDefault Metric takeoff read '{NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.RiderDefault(Units.Metric))}'");
            Require(NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.RiderDefault(Units.Imperial)) == "10.8 kn",
                $"RiderDefault Imperial takeoff read '{NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.RiderDefault(Units.Imperial))}'");
            Require(NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.ScientificLegacy(Units.Metric)) == "5.6 m/s",
                $"ScientificLegacy Metric takeoff read '{NotebookWorkspaceView.TakeoffCell(withTakeoff, UnitPreferences.ScientificLegacy(Units.Metric))}'");
        });
    }

    private static CandidateOperatingPointSummary Point(string id, double knots) =>
        new(id, knots, 2.0, 0.4, 0.01, 30, null, null, 1e6, null, null, null, null, null, null, null, false, "test", null, 0);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
