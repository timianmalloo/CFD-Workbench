using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>Shared Studio and CLI reading surface. No stored assertion grants evidence or approval.</summary>
public sealed record CouncilDesignReview(string Stage, string Provider, string Model, string Answer, string FoilDsl,
    bool Withheld, CouncilSourceAssessment? Geometry)
{
    /// <summary>The shape that the words ask for and that the fixed reply format of the council does not hold; null when it lacks none. A council that writes the source of a wing can draw every shape.</summary>
    // simplify: the format names neither the sheared ellipse nor the crested gull. Upgrade: when it does, this goes.
    public static string? ShapeNotHeld(WingDesignBrief brief, CouncilMode mode) => mode == CouncilMode.NativeSource ? null
        : (WingOutlineWords.AsksForShearedEllipse(brief.RawUserPrompt), WingArch.AsksForGull(brief.RawUserPrompt)) switch
        {
            (true, true) => "a sheared ellipse or a gull with its crest inside the half span",
            (true, false) => "a sheared ellipse",
            (false, true) => "a gull with its crest inside the half span",
            _ => null
        };

    /// <summary>What a person reads before anything is sent, on both ways; each way adds how to get the shape (COPY-2656).</summary>
    public static string ShapeNotHeldLine(string shape) => $"This council answers in a fixed format that cannot hold {shape} yet. Its wings will have another shape.";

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

    /// <summary>The mode line of a consent, with what happens to the words of the brief.</summary>
    public static string ModeLine(CouncilMode mode, string? typed) => ModeText(mode) +
        (mode == CouncilMode.NativeSource || string.IsNullOrWhiteSpace(typed) ? "" : ". Your written request is not sent.");

    /// <summary>The words that every seat gets, exactly as they leave; null when none are sent.</summary>
    public static string? OutgoingWords(CouncilBatchConsent consent)
    {
        if (!consent.UsesSourceReplies) return null;
        using var packet = JsonDocument.Parse(consent.Packet.CanonicalText);
        return packet.RootElement.GetProperty("userPrompt").GetString();
    }

    /// <summary>What a person must know before the send, for the card and the CLI (COPY-2129..2133).</summary>
    public static IReadOnlyList<string> Disclosures(CouncilBatchConsent consent)
    {
        var lines = new List<string>();
        if (consent.UsesSourceReplies)
        {
            lines.Add("Workbench sends your words separately from the shared packet and instructions. Later rounds share " +
                "blind answers, drafts and local checks. Each model can explain its reasoning and propose a complete " +
                "FoilDSL design. This review checks geometry only. It cannot apply a design or start a solve.");
            lines.Add("The answer and the draft of each model go to the other providers in this council. " +
                "The terms of each provider govern what it keeps.");
            lines.Add("Names of people, e-mail addresses and phone numbers that you type are not removed.");
            lines.Add("The evaluation of a model does not cover full FoilDSL answers.");
        }
        using var packet = JsonDocument.Parse(consent.Packet.CanonicalText);
        if (packet.RootElement.TryGetProperty("sessionContext", out _))
            lines.Add("Also sent: how many turns, blocking issues and repairs this session had, and how its last step ended. " +
                "No earlier message is sent.");
        return lines;
    }

    /// <summary>The sentence for a review state (COPY-2117..2119 and 2123).</summary>
    internal static string Sentence(CouncilReview review, IReadOnlyList<CouncilSeatSnapshot> seats, int drafts, int passed)
    {
        string Named(IReadOnlyList<(string SeatId, string Stage)> gaps) => string.Join("; ", gaps.GroupBy(g => g.SeatId)
            .Select(g => $"{Label(g.Key)} ({string.Join(", ", g.Select(x => x.Stage))})")) + ". ";
        string Label(string seatId)
        {
            string kind = seats.First(s => s.SeatId == seatId).ProviderKind;
            return Enum.TryParse<AssistantProviderKind>(kind, out var known) ? MultiModelRigorCouncil.ProviderLabel(known) : kind;
        }
        return review.State switch
        {
            CouncilReviewState.Complete => string.Create(CultureInfo.InvariantCulture, $"Design review complete. Drafts received: {drafts}. Drafts that passed the geometry check: {passed}. ") +
                "Inspect the model answers and Workbench assessments. No design was applied.",
            CouncilReviewState.Partial => "Design review incomplete. " +
                (review.Missing.Count > 0 ? "Missing: " + Named(review.Missing) : "") +
                (review.Withheld.Count > 0 ? "Draft not shown to the other models: " + Named(review.Withheld) : "") + "No design was applied.",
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
        // Counted from the drafts themselves: a stored verdict is a claim of the file.
        var drafts = Read(report).Where(a => a.Geometry != null).ToArray();
        return Sentence(WingCouncilReport.ReviewOf(report.Seats, report.Facts), report.Seats, drafts.Length,
            drafts.Count(a => a.Geometry!.Certified));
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
