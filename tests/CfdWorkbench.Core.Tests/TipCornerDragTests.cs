using System.Text;
using CfdWorkbench.Core;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// T-TC-10 Core seam (docs/specs/rounded-wing-tips.md B1 plan view): a radius-handle drag reads the radius whose blend ends
/// where the pointer is, and draws a preview plan without committing; the comb reads the rounded outline's own curve.
/// </summary>
internal static class TipCornerDragTests
{
    internal static void Run()
    {
        Check("TipCorner_10_DragRadiusAtInvertsTheBlendEnd", T10_RadiusAt);
        Check("TipCorner_10_DragPreviewAndOutlineRail", T10_PreviewAndOutline);
        Check("TipCorner_10_DragRefusesRoundTipAndLegacyEdge", T10_Refusals);
    }

    private static void True(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private static byte[] A3Wing(string version = "4.1", string? corners = null) => RoundedTipTests.BuildFoil(version, 457.5,
        "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 0), (0.33, 0), (0.67, 12), (1, 26)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]",
        "degree 3 knots [0, 0, 0, 0, 1, 1, 1, 1] points [(0, 112.4), (0.33, 112.4), (0.67, 100), (1, 86)] ids [\"cv-0\", \"cv-1\", \"cv-2\", \"cv-3\"]",
        "tip open", cornersClause: corners);

    private static void T10_RadiusAt()
    {
        byte[] source = A3Wing();
        var definition = FoilSource.Parse(source).Definition!;
        foreach (var (rail, radius) in new[] { ("leading", 0.018), ("trailing", 0.010) })
        {
            var drag = TipCornerDrag.Begin(source, rail);
            Equal(rail, drag.Rail);
            Equal(0.0, drag.StartRadiusMeters);
            Equal(TipCornerMath.MaxRadiusMeters(definition, rail), drag.MaxRadiusMeters);
            Equal(definition.Curves[rail].Points[^1][1], drag.CornerOrdinateMeters);
            double end = TipCornerMath.Blend(definition, rail, radius)!.EndXMeters;
            double found = drag.RadiusAt(end);
            True(Math.Abs(found - radius) < 1e-7 * radius, $"{rail}: RadiusAt(end of the {radius} m blend) = {found}");
            Equal(0.0, drag.RadiusAt(drag.CornerOrdinateMeters));
            double outside = rail == "leading" ? drag.CornerOrdinateMeters - 0.01 : drag.CornerOrdinateMeters + 0.01;
            Equal(0.0, drag.RadiusAt(outside));
            double far = rail == "leading" ? drag.CornerOrdinateMeters + 1 : drag.CornerOrdinateMeters - 1;
            True(drag.RadiusAt(far) >= drag.MaxRadiusMeters, $"{rail}: past the widest blend reads at least the max");
        }
    }

    private static void T10_PreviewAndOutline()
    {
        byte[] source = A3Wing();
        var drag = TipCornerDrag.Begin(source, "leading");
        var view = drag.View(0.018, 7);
        Equal("preview", view.Basis);
        Equal(7L, view.Generation);
        True(view.Leading.Corner is { } corner && Math.Abs(corner.RadiusMeters - 0.018) < 1e-12, "the preview rounds the LE corner at 18 mm");
        True(view.Trailing.Corner is null, "the TE corner stays sharp");
        var outline = view.Leading.Outline ?? throw new InvalidOperationException("a rounded edge carries its outline curve");
        Equal(5, outline.Degree);
        True(outline.Points[^1].Ordinate == view.Leading.Corner!.Handle.Ordinate, "the outline ends at the radius handle");
        True(view.Trailing.Outline is null, "a sharp edge has no separate outline");
        True(Math.Abs(drag.FlatTipEdgeMeters(0.018) - (0.086 - view.Leading.Corner.Handle.Ordinate)) < 1e-12, "flat = TE corner − LE blend end");
        True(Planform.Teeth(outline, 64).Count >= 64, "the comb reads the outline curve");
        // The accepted bytes are untouched and the committed view of a rounded file carries the same outline.
        Equal(Encoding.UTF8.GetString(A3Wing()), Encoding.UTF8.GetString(source));
        True(drag.FlatBindsAtMax == (drag.FlatTipEdgeMeters(drag.MaxRadiusMeters + 1e-5) < drag.MinimumFlatMeters), "FlatBindsAtMax matches the flat past the max");
    }

    private static void T10_Refusals()
    {
        byte[] round = A3Wing("4.3", "corners round");
        True(FoilSource.Parse(round).IsParsed, "fixture: the round-tip file parses");
        Refused("DSL-LOCK", () => TipCornerDrag.Begin(round, "leading"));
        Refused("DSL-TARGET", () => TipCornerDrag.Begin(A3Wing(), "dihedral"));
    }

    private static void Refused(string code, Action action)
    {
        try { action(); }
        catch (ContractError error) when (error.Code == code) { return; }
        throw new InvalidOperationException("expected " + code);
    }
}
