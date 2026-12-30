using System.Globalization;
using System.Text.Json;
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

    /// <summary>The sentence for a review state (COPY-2117..2119), or null for every other outcome.</summary>
    internal static string? Sentence(string? outcome) => outcome switch
    {
        nameof(CouncilOutcome.SourceComplete) => "Design review complete. Inspect the model answers and Workbench assessments. No design was applied.",
        nameof(CouncilOutcome.SourcePartial) => "Design review incomplete. Some answers are missing. No design was applied.",
        nameof(CouncilOutcome.SourceFailed) => "No valid opening answers. No design was applied.",
        _ => null
    };

    /// <summary>What Studio and the CLI say about the stored state, after the report has proved that its answers support it.</summary>
    public static string? StatusText(WingCouncilReport report)
    {
        var terminal = report.Facts.LastOrDefault(f => f.Kind == "terminal");
        if (terminal is not { Data.ValueKind: JsonValueKind.Object } || !terminal.Data.TryGetProperty("outcome", out var value) ||
            value.ValueKind != JsonValueKind.String || Sentence(value.GetString()) is not { } sentence) return null;
        report.VerifyArtifacts();
        return sentence;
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
