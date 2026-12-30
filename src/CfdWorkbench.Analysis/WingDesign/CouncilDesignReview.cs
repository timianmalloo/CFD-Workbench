using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>Shared Studio and CLI reading surface. No stored assertion grants evidence or approval.</summary>
public sealed record CouncilDesignReview(string Stage, string Provider, string Model, string Answer, string FoilDsl,
    bool Withheld, CouncilSourceAssessment? Geometry)
{
    public string AssessmentText
    {
        get
        {
            if (Withheld) return "Source withheld by the privacy check. No assessment.";
            if (Geometry is not { } g) return "Commentary only. No source supplied.";
            if (!g.Certified) return $"Draft failed the local geometry check ({g.Status}). No performance assessment.";
            static string Millimetres(double? value) => value is { } v
                ? (v * 1000).ToString("0.####", CultureInfo.InvariantCulture) + " mm" : "unassessed";
            string Chord(double? v) => v.HasValue && g.RootChordMeters is > 0
                ? Millimetres(v) + " (" + (100 * v.Value / g.RootChordMeters.Value).ToString("0.0000", CultureInfo.InvariantCulture) + "% of root)"
                : Millimetres(v);
            return $"Geometry passed the local check. Root {Millimetres(g.RootChordMeters)}. Corner chord {Chord(g.CornerChordMeters)}. " +
                $"Flat tip edge {Chord(g.FlatTipEdgeMeters)}. Leading radius {Millimetres(g.LeadingRadiusMeters)}. " +
                $"Trailing radius {Millimetres(g.TrailingRadiusMeters)}. " +
                (g.OutlineProjectionVerified ? "Rounded outline sampled on both surfaces." : "Rounded outline projection unverified.") +
                " Performance unassessed. No independent clearance.";
        }
    }

    /// <summary>The mode line of the consent card, the result card and the CLI (COPY-2124..2126).</summary>
    public static string ModeText(CouncilMode? mode) => mode switch
    {
        CouncilMode.NativeSource => "Mode: your written request, with full FoilDSL answers",
        CouncilMode.StructuredOnly => "Mode: structured numbers only",
        _ => "Mode: not recorded"
    };

    /// <summary>The sentence for a review state (COPY-2117..2119 and 2123).</summary>
    internal static string Sentence(CouncilReview review, IReadOnlyList<CouncilSeatSnapshot> seats)
    {
        string Label(string seatId)
        {
            string kind = seats.First(s => s.SeatId == seatId).ProviderKind;
            return Enum.TryParse<AssistantProviderKind>(kind, out var known) ? MultiModelRigorCouncil.ProviderLabel(known) : kind;
        }
        return review.State switch
        {
            CouncilReviewState.Complete => "Design review complete. Inspect the model answers and Workbench assessments. No design was applied.",
            CouncilReviewState.Partial => "Design review incomplete. Missing: " + string.Join("; ", review.Missing.GroupBy(m => m.SeatId)
                .Select(g => $"{Label(g.Key)} ({string.Join(", ", g.Select(m => m.Stage))})")) + ". No design was applied.",
            _ when review.BelowQuorum => "Design review failed. Fewer than two models remained. No design was applied.",
            _ => "No valid opening answers. No design was applied."
        };
    }

    /// <summary>What Studio and the CLI say about a native review, after the report has proved that its answers support the
    /// stored state. Null for a recipe run and for a review that was cancelled or stopped.</summary>
    public static string? StatusText(WingCouncilReport report)
    {
        var terminal = report.Facts.LastOrDefault(f => f.Kind == "terminal");
        if (terminal is not { Data.ValueKind: JsonValueKind.Object } || !terminal.Data.TryGetProperty("outcome", out var value) ||
            value.ValueKind != JsonValueKind.String || value.GetString()?.StartsWith("Source", StringComparison.OrdinalIgnoreCase) != true) return null;
        report.VerifyArtifacts();
        return Sentence(WingCouncilReport.ReviewOf(report.Seats, report.Facts), report.Seats);
    }

    public static IReadOnlyList<CouncilDesignReview> Read(WingCouncilReport report, CancellationToken cancellation = default)
    {
        if (!report.Facts.Any(f => f.Kind == "model-answer")) return [];
        report.VerifyArtifacts();
        var answers = new List<CouncilDesignReview>();
        foreach (var fact in report.Facts.Where(f => f.Kind == "model-answer"))
        {
            var data = fact.Data;
            var seat = report.Seats.Single(s => s.SeatId == data.GetProperty("seat").GetString());
            string source = data.GetProperty("foilDsl").GetString()!;
            answers.Add(new(fact.Stage, seat.ProviderKind, seat.ModelId, data.GetProperty("answer").GetString()!,
                source, data.GetProperty("withheld").GetBoolean(),
                source.Length == 0 ? null : CouncilSourceAssessment.Assess(source, cancellation)));
        }
        return answers;
    }
}
