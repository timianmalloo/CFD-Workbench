using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

/// <summary>Shared Studio and CLI reading surface. No stored assertion grants evidence or approval.</summary>
public sealed record CouncilDesignReview(string Stage, string Provider, string Model, string Answer, string FoilDsl,
    bool Withheld, CouncilSourceAssessment? Geometry)
{
    /// <summary>What the mends changed outside their faults, compared here from the stored drafts; null without a mend.</summary>
    public IReadOnlyList<string>? ChangedByMends { get; init; }

    private string MendText => ChangedByMends switch
    {
        null => "",
        { Count: 0 } => " The draft was mended by its model; the commentary was written for the first draft. Nothing else changed.",
        { } changes => " The draft was mended by its model; the commentary was written for the first draft. Also changed: " + string.Join("; ", changes) + "."
    };

    public string AssessmentText => GeometryText + MendText;

    private string GeometryText
    {
        get
        {
            if (Withheld) return "Source withheld by the privacy check. No assessment.";
            if (Geometry is not { } g) return "Commentary only. No source supplied.";
            if (g.Status == CouncilDrafts.NotMeasuredCode) return g.Fault!.Text + ". Its text is kept.";
            if (!g.Certified) return $"Draft failed the local geometry check ({g.Status})" + (g.Fault is { } fault ? (fault.Line is null ? ": " : " at ") + fault.Text : ".") + " It was not measured.";
            static string Millimetres(double? value) => value is { } v
                ? (v * 1000).ToString("0.####", CultureInfo.InvariantCulture) + " mm" : "unassessed";
            string Chord(double? v) => v.HasValue && g.RootChordMeters is > 0
                ? Millimetres(v) + " (" + (100 * v.Value / g.RootChordMeters.Value).ToString("0.0000", CultureInfo.InvariantCulture) + "% of root)"
                : Millimetres(v);
            return $"Geometry passed the local check. Root {Millimetres(g.RootChordMeters)}. Corner chord {Chord(g.CornerChordMeters)}. " +
                $"Flat tip edge {Chord(g.FlatTipEdgeMeters)}. Leading radius {Millimetres(g.LeadingRadiusMeters)}. " +
                $"Trailing radius {Millimetres(g.TrailingRadiusMeters)}. " +
                (g.OutlineProjectionVerified ? "Rounded outline sampled on both surfaces." : "Rounded outline projection unverified.") +
                " This check reads the geometry only. No independent clearance.";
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

    /// <summary>The first lines of a preview: the likely cost with its basis, the bound, and the money stop.</summary>
    public static IReadOnlyList<string> CostLines(CouncilBatchConsent consent) =>
        [.. CouncilModelTable.CostLines(consent, System.Text.Encoding.UTF8.GetByteCount(consent.Packet.CanonicalText)), .. consent.Earlier.Lines];

    /// <summary>What a person must know before the send, for the card and the CLI (COPY-2129..2133).</summary>
    public static IReadOnlyList<string> Disclosures(CouncilBatchConsent consent)
    {
        var lines = new List<string>();
        if (consent.UsesSourceReplies)
        {
            lines.Add("Workbench sends your words separately from the shared packet and instructions. Later rounds share " +
                "blind answers, drafts and local checks. Each model can explain its reasoning and propose a complete " +
                "FoilDSL design. The review applies no design and starts no solve. In Studio, each draft is then measured against your brief on this computer, as an estimate, and you choose whether to apply one. The command line does not measure them.");
            lines.Add("The answer and the draft of each model go to the other providers in this council. " +
                "The terms of each provider govern what it keeps.");
            lines.Add("Names of people, e-mail addresses and phone numbers that you type are not removed.");
            lines.Add("The evaluation of a model does not cover full FoilDSL answers.");
        }
        if (consent.UsesSourceReplies)
            lines.Add($"A draft that fails the local check goes back to its own model, at most {CouncilBatchConsent.MendsPerDraft} times in a round. " +
                "If the coordinator gives no closing answer, the next model that answered closes.");
        lines.Add("If the connection breaks before a reply is whole, or a provider is busy or reports a fault of its own, the request is sent once more. It may be billed twice. " +
            "A reply that was cut for length is asked for once more when the model can write more. Nothing else is tried again: a refusal, a key that does not work, " +
            "or an account without credit ends that request. A repeat that your money stop cannot carry is not sent.");
        lines.Add("No time limit is set. You see how long each model takes, and you can skip one while the others go on.");
        using var packet = JsonDocument.Parse(consent.Packet.CanonicalText);
        if (packet.RootElement.TryGetProperty("sessionContext", out _))
            lines.Add("Also sent: how many turns, blocking issues and repairs this session had, and how its last step ended. " +
                "No earlier message is sent.");
        return lines;
    }

    /// <summary>The sentence for a review state (COPY-2117..2119 and 2123).</summary>
    /// <param name="passed">The drafts that passed the geometry check; null when they are not measured, and then nothing is said about it.</param>
    internal static string Sentence(CouncilReview review, IReadOnlyList<CouncilSeatSnapshot> seats, int drafts, int? passed, string? alone = null)
    {
        string Named(IReadOnlyList<(string SeatId, string Stage)> gaps) => string.Join("; ", gaps.GroupBy(g => g.SeatId)
            .Select(g => $"{Label(seats, g.Key)} ({string.Join(", ", g.Select(x => x.Stage))})")) + ". ";
        return review.State switch
        {
            CouncilReviewState.Complete => string.Create(CultureInfo.InvariantCulture, $"Design review complete. Drafts received: {drafts}. ") +
                (passed is { } good ? string.Create(CultureInfo.InvariantCulture, $"Drafts that passed the geometry check: {good}. ") : "") +
                "Inspect the model answers and Workbench assessments. No design was applied.",
            CouncilReviewState.Partial => "Design review incomplete. " +
                (review.Missing.Count > 0 ? "Missing: " + Named(review.Missing) : "") +
                (review.Withheld.Count > 0 ? "Draft not shown to the other models: " + Named(review.Withheld) : "") + "No design was applied.",
            _ when review.BelowQuorum => "This is not a council: " + (alone == null ? "no model was left. " :
                $"only {Label(seats, alone)} was left. What it wrote is one model's opinion. Nobody challenged it, and there was no vote and no agreement. ") + "No design was applied.",
            _ => "No valid opening answers. No design was applied."
        };
    }

    /// <summary>What Studio and the CLI say about a native review, after the report has proved that its answers support the
    /// stored state. Null for a recipe run and for a review that was cancelled or stopped.</summary>
    /// <param name="measure">False for a receipt that is kept before any draft is measured.</param>
    public static string? StatusText(WingCouncilReport report, bool measure = true)
    {
        var terminal = report.Facts.LastOrDefault(f => f.Kind == "terminal");
        if (terminal is not { Data.ValueKind: JsonValueKind.Object } || !terminal.Data.TryGetProperty("outcome", out var value) ||
            value.ValueKind != JsonValueKind.String || value.GetString()?.StartsWith("Source", StringComparison.OrdinalIgnoreCase) != true) return null;
        report.VerifyArtifacts();
        // Counted from the drafts themselves: a stored verdict is a claim of the file.
        int drafts = report.Facts.Count(f => f.Kind == "model-answer" && Text(f, "foilDsl") is { Length: > 0 });
        int? passed = measure || drafts == 0 ? Read(report).Count(a => a.Geometry is { Certified: true }) : null;
        return Sentence(report.Review(), report.Seats, drafts, passed, Alone(report.Seats, report.Facts, report.CountsSilentSeats())) + Closing(report.Seats, report.Facts) + Stopped(report.Facts);
    }

    /// <summary>The one seat that answered and was never lost; null when more or none are left.</summary>
    internal static string? Alone(IReadOnlyList<CouncilSeatSnapshot> seats, IReadOnlyList<CouncilFact> facts, bool countSilent = false)
    {
        var spoke = facts.Where(f => f.Kind == "model-answer").Select(f => Text(f, "seat")).ToHashSet();
        var lost = facts.Where(f => f.Kind == "seat-unavailable").Select(f => Text(f, "seat")).ToHashSet();
        string[] left = [.. seats.Select(s => s.SeatId).Where(id => !lost.Contains(id) && (countSilent || spoke.Contains(id)))];
        return left is [var one] ? one : null;
    }

    /// <summary>Who closed a review in place of the designated coordinator; empty when nobody did.</summary>
    internal static string Closing(IReadOnlyList<CouncilSeatSnapshot> seats, IReadOnlyList<CouncilFact> facts)
    {
        var passed = facts.Where(f => f is { Kind: "coordinator-succession", Stage: "converge" }).ToArray();
        if (passed.Length == 0 || !facts.Any(f => f is { Kind: "model-answer", Stage: "converge" })) return "";
        return $" {Label(seats, Text(passed[^1], "to"))} closed the review in place of {Label(seats, Text(passed[0], "from"))}" +
            $" ({MultiModelRigorCouncil.PlainReasonForCode(Text(passed[0], "reason"))}).";
    }

    /// <summary>That the person's money stop ended the run before its last stage; empty when it did not.</summary>
    internal static string Stopped(IReadOnlyList<CouncilFact> facts) =>
        facts.FirstOrDefault(f => f.Kind == "money-stop" && Text(f, "withheld") == "stage") is { } stop
            ? $" Stopped at your limit of {Money(stop, "limitDollars")}: the rest could not carry another round. The finished calls cost {Money(stop, "measuredDollars")}{Uncounted(facts)}. What they gave is kept." : "";

    private static string Uncounted(IReadOnlyList<CouncilFact> facts) => facts.Count(f => f.Kind == "attempt" &&
        f.Data.ValueKind == JsonValueKind.Object && Text(f, "costDollars") != null) is var silent and > 0
            ? string.Create(CultureInfo.InvariantCulture, $", and {silent} {(silent == 1 ? "request" : "requests")} without a final cost come on top") : "";

    private static string Money(CouncilFact fact, string name) => fact.Data.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number ? CouncilModelTable.Measured(value.GetDecimal(), name == "measuredDollars" && fact.Data.TryGetProperty("measuredIsAtMost", out _)) : "an amount that is not recorded";

    private static string? Text(CouncilFact fact, string name) =>
        fact.Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Label(IReadOnlyList<CouncilSeatSnapshot> seats, string? seatId)
    {
        string kind = seats.FirstOrDefault(s => s.SeatId == seatId)?.ProviderKind ?? "A model";
        return Enum.TryParse<AssistantProviderKind>(kind, out var known) ? MultiModelRigorCouncil.ProviderLabel(known) : kind;
    }

    /// <summary>What happened to each reply that did not simply arrive: cut, skipped, refused, lost, mended or passed on.</summary>
    public static IReadOnlyList<string> Events(WingCouncilReport report)
    {
        var lines = new List<string>();
        foreach (var fact in report.Facts.Where(f => f.Data.ValueKind == JsonValueKind.Object))
        {
            var seat = report.Seats.FirstOrDefault(s => s.SeatId == Text(fact, "seat"));
            string who = $"{seat?.ModelId} · {fact.Stage}";
            if (fact.Kind == "attempt" && fact.Data.TryGetProperty("costNotWritten", out _)) lines.Add($"{who}: {MultiModelRigorCouncil.CostNotWritten}");
            string? line = fact.Kind switch
            {
                "attempt" when Text(fact, "code") == "ASSISTANT-RESPONSE-TRUNCATED" => who + ": the reply was cut off" +
                    (Whole(fact, "maxOutputTokens") is { } tokens
                        ? string.Create(CultureInfo.InvariantCulture, $" at {tokens:N0} output tokens, thinking {(CouncilModelTable.Find(seat?.ModelId ?? "") is { ReasoningBeside: > 0 } ? "not counted" : "included")}") +
                            (CouncilModelTable.Find(seat?.ModelId ?? "")?.MaxOutputTokens == tokens ? ", the most that this model can write." : ".")
                        : " at the output limit."),
                "attempt" when Text(fact, "result") == "aborted" => who + ": stopped by you. The request may still be billed.",
                "attempt" when Text(fact, "code") is { } code => $"{who}: {MultiModelRigorCouncil.PlainReasonForCode(code)}." +
                    (Text(fact, "result") != "lost" && Text(fact, "billing") != null ? " It was sent again and may be billed twice." : ""),
                "draft-mend" => string.Create(CultureInfo.InvariantCulture, $"{who}: draft returned, mend {Whole(fact, "mend")} of {CouncilBatchConsent.MendsPerDraft} ({Text(fact, "status")}") +
                    (Whole(fact, "line") is { } at ? $", line {at}" : "") + $"): {Text(fact, "words")}" +
                    (fact.Data.TryGetProperty("received", out var received) && received.ValueKind == JsonValueKind.True ? "" : " No mended draft came back."),
                "money-stop" => Text(fact, "withheld") switch
                {
                    "mend" => who + ": no further mend was sent. Your limit is near, and the closing answer goes first.",
                    "repeat" => who + ": the failed request was not repeated. Your limit is reached.",
                    _ => $"Stopped at your limit of {Money(fact, "limitDollars")} before stage {fact.Stage}. The finished calls cost {Money(fact, "measuredDollars")}."
                },
                "coordinator-succession" => $"The closing role passed from {Label(report.Seats, Text(fact, "from"))} to {Label(report.Seats, Text(fact, "to"))} " +
                    $"({MultiModelRigorCouncil.PlainReasonForCode(Text(fact, "reason"))}).",
                _ => null
            };
            if (line != null) lines.Add(line);
        }
        return lines;

        static int? Whole(CouncilFact fact, string name) => fact.Data.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int whole) ? whole : null;
    }

    // Compared again from the drafts: a stored list of changes is a claim of the file.
    private static IReadOnlyList<string>? MendsOf(WingCouncilReport report, string seat, string stage, string last, CancellationToken cancellation)
    {
        string[] replaced = [.. report.Facts.Where(f => f.Kind == "draft-mend" && f.Stage == stage && f.Data.ValueKind == JsonValueKind.Object && Text(f, "seat") == seat)
            .Select(f => Text(f, "replacedFoilDsl")).OfType<string>()];
        var changes = new List<string>();
        bool mended = false;
        for (int i = 0; i < replaced.Length; i++)
        {
            string next = i + 1 < replaced.Length ? replaced[i + 1] : last;
            if (next == replaced[i]) continue;
            mended = true;
            var before = CouncilSourceAssessment.OfReply(replaced[i], cancellation);
            changes.AddRange(CouncilMendDiff.Outside(CouncilMendDiff.Of(replaced[i], next, before.Status, before.Fault)));
        }
        return mended ? changes : null;
    }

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
                source.Length == 0 ? null : CouncilSourceAssessment.OfReply(source, cancellation))
                { ChangedByMends = source.Length == 0 ? null : MendsOf(report, seat.SeatId, fact.Stage, source, cancellation) });
        }
        return answers;
    }
}
