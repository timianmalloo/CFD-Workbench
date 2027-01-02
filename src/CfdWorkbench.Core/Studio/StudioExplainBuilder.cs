using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Core.Studio;

public enum StudioExplainFocus
{
    Overview,
    Section,
    Planform,
    TipAndTwist,
    Stiffness,
    Hydrodynamics,
    LastDecision
}

public sealed record StudioExplainStationSummary(
    double Eta,
    string ProfileId,
    string Designation,
    string FamilyLabel,
    double ChordMm,
    double ThicknessPercent,
    double ThicknessPeakChordPercent,
    double CamberPercent,
    double CamberPeakChordPercent,
    double TwistDeg,
    double ElevationMm);

public sealed record StudioExplainScalarFact(
    string Name,
    double Value,
    string Unit,
    string Source);

public sealed record StudioExplainReport(
    StudioExplainFocus Focus,
    string Topic,
    string Headline,
    string ExplanationText,
    IReadOnlyList<StudioExplainStationSummary> Stations,
    IReadOnlyList<StudioExplainScalarFact> Facts);

/// <summary>
/// Pure zero-I/O deterministic foil-design rationale generator for <c>/explain [&lt;topic&gt;] [--offline]</c>.
/// Extracts station section profiles, measured thickness/camber distributions, planform ratios, washout, tip corners,
/// and <see cref="FoilReq2Document"/> design targets, and produces both human-readable rationale (clean under
/// <c>LAB-01</c>, <c>FR-020</c>, and Ruling 329 D1) and scalar grounding facts for <c>ContextualQa</c> (<c>COMMIT-04</c>:
/// zero raw coordinate export).
/// </summary>
public static class StudioExplainBuilder
{
    private static readonly Lazy<IReadOnlyDictionary<string, CatalogEntry>> CatalogById = new(() =>
    {
        try
        {
            return Catalog.Load().ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        }
        catch (ContractError)
        {
            return new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
        }
    });

    private static readonly double[] ChordSampleGrid = CreateUniformGrid(41);

    private static readonly Regex UpperIdHyphenDigit = new(
        @"\b([A-Z]{2,})-(\d)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static StudioExplainFocus ClassifyFocus(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
            return StudioExplainFocus.Overview;

        string lower = topic.Trim().ToLowerInvariant();
        if (ContainsAny(lower, "last decision", "council decision", "veto", "why infeasible"))
            return StudioExplainFocus.LastDecision;
        if (lower is "overview" or "all" or "foil" or "wing" or "design")
            return StudioExplainFocus.Overview;

        if (ContainsAny(lower, "section", "profile", "airfoil", "camber", "naca", "eppler", "speer", "cst", "foil choice", "root profile", "tip profile"))
            return StudioExplainFocus.Section;

        if (ContainsAny(lower, "stiff", "deflect", "structural", "laminate", "modulus", "carbon", "beam", "spar", "jump", "bend"))
            return StudioExplainFocus.Stiffness;

        if (ContainsAny(lower, "tip", "washout", "twist", "corner", "ventilat", "breach", "anhedral", "dihedral"))
            return StudioExplainFocus.TipAndTwist;

        if (ContainsAny(lower, "planform", "span", "area", "aspect", "taper", "sweep", "straighten", "chord", "outline") ||
            Regex.IsMatch(lower, @"\bar\b", RegexOptions.CultureInvariant))
            return StudioExplainFocus.Planform;

        if (ContainsAny(lower, "cavitat", "vcrit", "suction", "cp", "takeoff", "stall", "glide", "drag", "lift", "speed", "carv", "pitch", "hydro"))
            return StudioExplainFocus.Hydrodynamics;

        if (ContainsAny(lower, "thickness", "t/c", "tc"))
            return StudioExplainFocus.Section;

        return StudioExplainFocus.Overview;
    }

    /// <summary>
    /// Returns true when a plain-English open-wing turn is an explanatory question (e.g. <c>"why this foil section?"</c>
    /// or <c>"explain the foil section choice"</c>) rather than a geometry mutation request.
    /// </summary>
    public static bool LooksLikeDesignQuestion(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
            return false;
        string trimmed = prompt.Trim();
        if (trimmed.StartsWith('/'))
            return false;
        string lower = trimmed.ToLowerInvariant();
        if (lower.StartsWith("explain ", StringComparison.Ordinal) ||
            lower.Equals("explain", StringComparison.Ordinal) ||
            lower.StartsWith("why ", StringComparison.Ordinal) ||
            lower.StartsWith("how does ", StringComparison.Ordinal) ||
            lower.StartsWith("how do ", StringComparison.Ordinal) ||
            lower.StartsWith("what section", StringComparison.Ordinal) ||
            lower.StartsWith("which section", StringComparison.Ordinal) ||
            lower.StartsWith("what is ", StringComparison.Ordinal))
        {
            return true;
        }
        if (ContainsAny(lower, "make ", "set ", "change ", "increase ", "decrease ", "reduce ", "widen ", "narrow ", "add ", "round ", "sharpen ", "straighten "))
            return false;
        return trimmed.EndsWith('?');
    }

    public static string ExplainLastDecision(StudioDecisionSnapshot? decision, Func<StudioExplainScalarFact, string>? format = null)
    {
        if (decision is null)
            return "No decision recorded in this session yet. Run /wing with a brief first.";
        var lines = new List<string> { $"{decision.DecisionKind} · {decision.Outcome}" };
        if (decision.ParticipatingProviders is { Count: > 0 } providers)
            lines.Add("Council · " + string.Join(", ", providers));
        if (decision.SelectedCandidateSlug is { } slug)
            lines.Add($"Selected {slug} · {decision.SelectedArchetype}");
        lines.Add(StudioRecords.JoinChunks(decision.RationaleLines));
        if (decision.StandingVetoes is { Count: > 0 } vetoes)
            lines.Add("Standing vetoes · " + string.Join(" · ", vetoes));
        if (decision.AppliedRepairs is { Count: > 0 } repairs)
            lines.Add("Applied repairs · " + string.Join(" · ", repairs));
        lines.AddRange(DecisionLines(decision, format));
        lines.Add("Use /analyze to check limits or /grill to adjust the brief.");
        return ScrubCopy(string.Join("\n", lines));
    }

    /// <summary>
    /// The numbers of a decision. A local estimate stored without its speed keeps its lift, and its drag and ratio are not shown: at that time
    /// a part of the wing without section drag was left out of the sum. Beside an open wing at another speed, load or water nothing is compared.
    /// </summary>
    /// <param name="beside">The numbers of the open wing's verdict when both stand in one text.</param>
    public static IReadOnlyList<string> DecisionLines(StudioDecisionSnapshot decision, Func<StudioExplainScalarFact, string>? format = null, IReadOnlyList<StudioExplainScalarFact>? beside = null)
    {
        ArgumentNullException.ThrowIfNull(decision);
        string Text(StudioExplainScalarFact fact) => format?.Invoke(fact) ?? FormattableString.Invariant($"{fact.Value:0.##} {fact.Unit}");
        // Until 2027 the takeoff speed was estimated at 8 degrees of wing angle. That is another number than the lowest speed of today.
        string Line(StudioExplainScalarFact fact) => $"{fact.Name} {Text(fact)}{(fact.Name == "Takeoff" ? ", by an earlier method; not comparable with a lowest speed" : "")}"; // COPY-2373
        var lines = new List<string>();
        var facts = decision.KeyMetrics ?? [];
        var local = facts.Where(f => f.Source == "local").ToArray();
        if (facts.Count == 0 && decision.SurfaceHash is not null) lines.Add("Lift and drag of this decision: not computed."); // COPY-2359
        lines.AddRange(facts.Except(local).Select(f => $"{f.Name} {Text(f)}"));
        if (local.Length == 0) return lines;
        if (local.FirstOrDefault(f => f.Name == "Speed") is not { } speed)
        {
            if (local.FirstOrDefault(f => f.Name == "Lift") is { } lift) lines.Add($"Lift {Text(lift)}, speed not recorded. Drag not shown: older drags could leave out a part of the wing."); // COPY-2315
            lines.AddRange(local.Where(f => f.Name is "Takeoff" or "Lowest speed").Select(Line));
        }
        else if (beside is not null && PointFacts.Select(p => (p.Name, Open: beside.FirstOrDefault(f => f.Name == p.Name), Then: local.FirstOrDefault(f => f.Name == p.Name), p.Same))
            .FirstOrDefault(p => p.Open is null != p.Then is null || (p.Open is { } a && Math.Abs(a.Value - p.Then!.Value) > p.Same)) is { Name: { } other } apart)
        {
            string Side(StudioExplainScalarFact? fact) => fact is null ? "not recorded" : Text(fact with { Value = Math.Round(fact.Value, 2) });
            lines.Add((other == "Speed" ? $"Not compared: this wing is at {Side(apart.Open)}, the last decision at {Side(apart.Then)}."
                : $"Not compared: {other.ToLowerInvariant()} {Side(apart.Open)} here, {Side(apart.Then)} at the last decision.") + " To compare two revisions, run both in 3D at the same speed, load and water, then type /compare r1 r2."); // COPY-2319
        }
        else lines.AddRange(local.Select(Line));
        return lines;
    }

    /// <summary>What makes two local estimates comparable, and how near two values of it are the same.</summary>
    private static readonly (string Name, double Same)[] PointFacts = [("Speed", 0.05), ("Load", 0.5), ("Water temperature", 0.05), ("Water density", 0.05)];

    public static StudioExplainReport BuildFromSession(AuthoringSession session, string? topic = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snap = session.Snapshot();
        var studioRec = session.ReadStudioSession();
        if (ClassifyFocus(topic) == StudioExplainFocus.LastDecision)
        {
            var decision = studioRec?.Decisions?.LastOrDefault();
            return new(StudioExplainFocus.LastDecision, topic!, "Last decision", ExplainLastDecision(decision), [], decision?.KeyMetrics ?? []);
        }
        FoilReq2Document? foilReq = null;
        if (studioRec?.FoilReqs is { Count: > 0 } versions)
        {
            var parsedReq = FoilReq2Parser.Parse(StudioRecords.JoinChunks(versions[^1].DslLines));
            if (parsedReq.IsValid)
                foilReq = parsedReq.Document;
        }
        int ord = session.AcceptedByLabel(snap.AcceptedId)?.Ordinal ?? 1;
        return BuildFromBytes(snap.Source, topic, foilReq, revisionLabel: $"r{Math.Max(1, ord)}");
    }

    public static StudioExplainReport BuildFromBytes(
        byte[] foilDslBytes,
        string? topic = null,
        FoilReq2Document? foilReq = null,
        string revisionLabel = "r1")
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        var parsed = FoilSource.Parse(foilDslBytes);
        if (!parsed.IsParsed)
            throw new ContractError("STU-EXPLAIN-INPUT", "Active hydrofoil source does not parse.");

        string normalizedTopic = string.IsNullOrWhiteSpace(topic) ? "overview" : topic.Trim();
        var focus = ClassifyFocus(normalizedTopic);
        var authored = parsed.Authored();
        var estimates = WingEstimates.From(foilDslBytes, "explain", 0);
        var tipState = TipCornerState.Of(foilDslBytes);

        double[] stationEtas = authored.Assignments.Count > 0
            ? authored.Assignments.Select(a => Math.Clamp(a.Eta, 0.0, 1.0)).Distinct().OrderBy(e => e).ToArray()
            : [0.0, 1.0];
        if (stationEtas.Length == 1)
            stationEtas = [0.0, 1.0];

        var sampled = Placement.Sections(foilDslBytes, stationEtas, ChordSampleGrid, CancellationToken.None);
        var stations = new List<StudioExplainStationSummary>(sampled.Count);
        var facts = new List<StudioExplainScalarFact>();

        double spanMm = estimates.SpanMeters * 1000.0;
        double areaCm2 = estimates.AreaSquareMeters * 1e4;
        double rootChordMm = estimates.RootChordMeters * 1000.0;
        double tipChordMm = (tipState?.FlatTipEdgeMeters ?? estimates.TipChordMeters) * 1000.0;
        double taper = estimates.RootChordMeters > 1e-6
            ? (tipState?.FlatTipEdgeMeters ?? estimates.TipChordMeters) / estimates.RootChordMeters
            : 1.0;

        double spanDelta = sampled[^1].Frame.SpanMeters - sampled[0].Frame.SpanMeters;
        double midRoot = 0.5 * (sampled[0].Frame.LeadingMeters + sampled[0].Frame.TrailingMeters);
        double midTip = 0.5 * (sampled[^1].Frame.LeadingMeters + sampled[^1].Frame.TrailingMeters);
        double midSweepDeg = spanDelta > 1e-9 ? Math.Atan2(midTip - midRoot, spanDelta) / PlacementRule.RadiansPerDegree : 0.0;

        facts.Add(new("span (mm)", Math.Round(spanMm, 1), "mm", "geometry"));
        facts.Add(new("projected area (cm2)", Math.Round(areaCm2, 1), "cm2", "geometry"));
        facts.Add(new("aspect ratio", Math.Round(estimates.AspectRatio, 2), "", "geometry"));
        facts.Add(new("root chord (mm)", Math.Round(rootChordMm, 1), "mm", "geometry"));
        facts.Add(new("tip chord (mm)", Math.Round(tipChordMm, 1), "mm", "geometry"));
        facts.Add(new("taper ratio", Math.Round(taper, 2), "", "geometry"));
        facts.Add(new("mid-chord sweep", Math.Round(midSweepDeg, 1), "deg", "geometry"));

        for (int i = 0; i < sampled.Count; i++)
        {
            var s = sampled[i];
            var assign = NearestAssignment(authored.Assignments, s.Frame.Eta);
            string profileId = assign?.ProfileName ?? "custom-section";
            var (designation, familyLabel) = ResolveProfileMetadata(profileId);

            double maxT = 0.0;
            double maxTX = 0.30;
            for (int k = 0; k < s.Thickness.Count && k < s.X.Count; k++)
            {
                if (s.Thickness[k] > maxT)
                {
                    maxT = s.Thickness[k];
                    maxTX = s.X[k];
                }
            }

            double maxC = 0.0;
            double maxCX = 0.40;
            for (int k = 0; k < s.Camber.Count && k < s.X.Count; k++)
            {
                double absC = Math.Abs(s.Camber[k]);
                if (absC > Math.Abs(maxC))
                {
                    maxC = s.Camber[k];
                    maxCX = s.X[k];
                }
            }

            double chordMm = s.Frame.ChordMeters * 1000.0;
            double tcPct = maxT * 100.0;
            double tcXPct = maxTX * 100.0;
            double camPct = maxC * 100.0;
            double camXPct = maxCX * 100.0;
            double elevMm = s.Frame.ElevationMeters * 1000.0;

            stations.Add(new StudioExplainStationSummary(
                Eta: s.Frame.Eta,
                ProfileId: profileId,
                Designation: designation,
                FamilyLabel: familyLabel,
                ChordMm: chordMm,
                ThicknessPercent: tcPct,
                ThicknessPeakChordPercent: tcXPct,
                CamberPercent: camPct,
                CamberPeakChordPercent: camXPct,
                TwistDeg: s.Frame.TwistDegrees,
                ElevationMm: elevMm));

            string stationTag = i == 0 ? "root" : (i == sampled.Count - 1 ? "tip" : string.Create(CultureInfo.InvariantCulture, $"eta {s.Frame.Eta:0.00}"));
            facts.Add(new($"{stationTag} station eta", Math.Round(s.Frame.Eta, 2), "", "section geometry"));
            facts.Add(new($"{stationTag} chord (mm)", Math.Round(chordMm, 1), "mm", "section geometry"));
            facts.Add(new($"{stationTag} thickness ratio (%)", Math.Round(tcPct, 1), "%", "section geometry"));
            facts.Add(new($"{stationTag} thickness peak (% chord)", Math.Round(tcXPct, 0), "%", "section geometry"));
            facts.Add(new($"{stationTag} camber (%)", Math.Round(camPct, 2), "%", "section geometry"));
            facts.Add(new($"{stationTag} camber peak (% chord)", Math.Round(camXPct, 0), "%", "section geometry"));
            facts.Add(new($"{stationTag} geometric twist", Math.Round(s.Frame.TwistDegrees, 2), "deg", "section geometry"));
        }

        if (tipState is not null)
        {
            if (tipState.LeadingRadiusMeters is { } leM)
                facts.Add(new("tip leading corner radius (mm)", Math.Round(leM * 1000.0, 1), "mm", "tip geometry"));
            if (tipState.TrailingRadiusMeters is { } teM)
                facts.Add(new("tip trailing corner radius (mm)", Math.Round(teM * 1000.0, 1), "mm", "tip geometry"));
        }

        var rootSt = stations[0];
        var tipSt = stations[^1];
        double washoutDeltaDeg = tipSt.TwistDeg - rootSt.TwistDeg;
        double rootBeamDepthMm = rootSt.ChordMm * (rootSt.ThicknessPercent / 100.0);
        facts.Add(new("washout twist delta", Math.Round(washoutDeltaDeg, 2), "deg", "section geometry"));
        facts.Add(new("root physical beam depth (mm)", Math.Round(rootBeamDepthMm, 1), "mm", "stiffness sizing"));

        string briefContext = DescribeBriefContext(foilReq);

        string headline;
        var sb = new StringBuilder();
        switch (focus)
        {
            case StudioExplainFocus.Section:
                headline = $"Foil section rationale ({SafeCleanToken(revisionLabel)})";
                AppendSectionRationale(sb, stations, rootBeamDepthMm, foilReq, briefContext);
                break;

            case StudioExplainFocus.Planform:
                headline = $"Planform and sweep rationale ({SafeCleanToken(revisionLabel)})";
                AppendPlanformRationale(sb, spanMm, areaCm2, estimates.AspectRatio, rootChordMm, tipChordMm, taper, midSweepDeg, foilReq, briefContext);
                break;

            case StudioExplainFocus.TipAndTwist:
                headline = $"Tip geometry and washout rationale ({SafeCleanToken(revisionLabel)})";
                AppendTipAndTwistRationale(sb, rootSt, tipSt, washoutDeltaDeg, tipChordMm, tipState, briefContext);
                break;

            case StudioExplainFocus.Stiffness:
                headline = $"Structural thickness and stiffness rationale ({SafeCleanToken(revisionLabel)})";
                AppendStiffnessRationale(sb, rootSt, tipSt, spanMm, estimates.AspectRatio, rootBeamDepthMm, foilReq);
                break;

            case StudioExplainFocus.Hydrodynamics:
                headline = $"Hydrodynamic envelope rationale ({SafeCleanToken(revisionLabel)})";
                AppendHydroRationale(sb, rootSt, tipSt, areaCm2, estimates.AspectRatio, washoutDeltaDeg, foilReq, briefContext);
                break;

            default:
                headline = $"Design rationale overview ({SafeCleanToken(revisionLabel)})";
                AppendOverviewRationale(sb, stations, spanMm, areaCm2, estimates.AspectRatio, taper, midSweepDeg, washoutDeltaDeg, rootBeamDepthMm, tipState, foilReq, briefContext);
                break;
        }

        string cleanHeadline = ScrubCopy(headline);
        string cleanBody = ScrubCopy(sb.ToString().Trim());
        string full = cleanHeadline + "\n" + cleanBody;
        if (Encoding.UTF8.GetByteCount(full) > 960)
            full = PromptRedactor.TruncateUtf8RuneSafe(full, 960, "…").Text;

        if (!StudioNarrativeBuilder.IsCopyClean(full, out string? violation))
            throw new ContractError("STU-COPY-VIOLATION", $"Studio explain output failed copy hygiene check on '{violation}'.");

        return new StudioExplainReport(focus, normalizedTopic, cleanHeadline, full, stations, facts);
    }

    private static void AppendSectionRationale(
        StringBuilder sb,
        IReadOnlyList<StudioExplainStationSummary> stations,
        double rootBeamDepthMm,
        FoilReq2Document? foilReq,
        string briefContext)
    {
        var root = stations[0];
        var tip = stations[^1];
        bool sameRootTip = string.Equals(root.ProfileId, tip.ProfileId, StringComparison.OrdinalIgnoreCase);

        if (sameRootTip && stations.All(s => string.Equals(s.ProfileId, root.ProfileId, StringComparison.OrdinalIgnoreCase)))
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"- Active section: {root.Designation} ({root.ProfileId}, {root.FamilyLabel} family) carried across the span ({root.ThicknessPercent:0.0}% thickness at {root.ThicknessPeakChordPercent:0}% chord, {root.CamberPercent:0.00}% max camber near {root.CamberPeakChordPercent:0}% chord)."));
        }
        else
        {
            sb.AppendLine("- Spanwise section loft:");
            foreach (var st in stations)
            {
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  eta {st.Eta:0.00}: {st.Designation} ({st.ProfileId}, {st.FamilyLabel}) — chord {st.ChordMm:0.0} mm, thickness {st.ThicknessPercent:0.0}% at {st.ThicknessPeakChordPercent:0}% chord, camber {st.CamberPercent:0.00}% at {st.CamberPeakChordPercent:0}% chord, twist {st.TwistDeg:+0.00;-0.00;0.00} deg."));
            }
        }

        string camberBehavior = Math.Abs(root.CamberPercent) switch
        {
            < 0.15 => "Nearly symmetric camber minimizes zero-lift pitching moment and high-speed drag, trading away low-speed pumping lift.",
            < 1.8 => "Light-to-moderate camber keeps profile drag and suction peaks low at high speed while still generating steady cruise lift.",
            < 3.0 => "Moderate positive camber shifts the lift bucket toward early takeoff, low-stall transitions, and controllable pitch trim during carving.",
            _ => "Higher positive camber prioritizes low-speed lift-off and pump glide at the expense of stronger upper-surface suction at top speed."
        };
        sb.AppendLine("- Camber choice: " + camberBehavior);

        string thicknessBehavior = root.ThicknessPercent switch
        {
            < 8.8 => string.Create(CultureInfo.InvariantCulture,
                $"Thin {root.ThicknessPercent:0.0}% root thickness ({rootBeamDepthMm:0.0} mm physical root depth) lowers form drag and delays cavitation inception at high speed, requiring high-modulus carbon to limit flex."),
            < 11.0 => string.Create(CultureInfo.InvariantCulture,
                $"Balanced {root.ThicknessPercent:0.0}% root thickness yields {rootBeamDepthMm:0.0} mm physical beam depth at the root, balancing leading-edge angle-of-attack tolerance and cavitation margin against bending stiffness."),
            _ => string.Create(CultureInfo.InvariantCulture,
                $"Full {root.ThicknessPercent:0.0}% root thickness provides {rootBeamDepthMm:0.0} mm physical root depth (bending stiffness scales with thickness cubed) and a forgiving leading-edge radius against sudden angle-of-attack spikes in waves and jumps.")
        };
        sb.AppendLine("- Thickness choice: " + thicknessBehavior);

        if (!sameRootTip)
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"- Root-to-tip transition: blending from {root.ProfileId} ({root.ThicknessPercent:0.0}% thickness, {root.CamberPercent:0.00}% camber) inboard to {tip.ProfileId} ({tip.ThicknessPercent:0.0}% thickness, {tip.CamberPercent:0.00}% camber) outboard concentrates structural depth at the root while keeping the outer panel thinner to raise local cavitation inception speed."));
        }

        if (!string.IsNullOrWhiteSpace(briefContext))
            sb.AppendLine("- Brief alignment: " + briefContext);

        sb.Append("- Section trade-off levers: thicker or more cambered hydrofoil sections (such as cfdw-surf-118) lower takeoff speed and stiffen the root spar, whereas thinner low-camber sections (such as cfdw-dw-092 or cfdw-race-085) raise the high-speed cavitation ceiling.");
        if (foilReq?.Stiffness is not null)
        {
            sb.AppendLine();
            sb.Append("- Note: " + StudioNarrativeBuilder.SizingOnlyDisclosureText);
        }
    }

    private static void AppendPlanformRationale(
        StringBuilder sb,
        double spanMm,
        double areaCm2,
        double aspectRatio,
        double rootChordMm,
        double tipChordMm,
        double taper,
        double midSweepDeg,
        FoilReq2Document? foilReq,
        string briefContext)
    {
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Planform dimensions: span {spanMm:0} mm, projected area {areaCm2:0} cm2, aspect ratio {aspectRatio:0.00}, root chord {rootChordMm:0.0} mm, tip chord {tipChordMm:0.0} mm (taper ratio {taper:0.00}), mid-chord sweep {midSweepDeg:+0.0;-0.0;0.0} deg."));

        string arNote = aspectRatio switch
        {
            < 7.2 => "Compact aspect ratio favors rapid rail-to-rail roll response and structural stiffness in steep surf.",
            < 9.8 => "Mid-high aspect ratio balances induced-drag reduction for swell glide against low roll inertia for tight carving turns.",
            _ => "High aspect ratio reduces lift-induced drag for downwind and race efficiency, trading wider turning radius and higher root bending moment."
        };
        sb.AppendLine("- Aspect ratio trade-off: " + arNote);

        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Taper and sweep: a {taper:0.00} taper ratio concentrates chord and spar thickness inboard while shedding tip area for looser turns; {midSweepDeg:+0.0;-0.0;0.0} deg mid-chord sweep helps directional stability and seaweed/ventilation shedding."));

        if (foilReq?.FindConstraint("max_span")?.Quantity is { } maxSpanQty && maxSpanQty.TryToMeters(out double maxSpanM))
        {
            double maxSpanMm = maxSpanM * 1000.0;
            double marginMm = maxSpanMm - spanMm;
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"- Span ceiling: active span {spanMm:0} mm sits {Math.Abs(marginMm):0} mm {(marginMm >= -0.5 ? "inside" : "above")} the {maxSpanMm:0} mm brief limit."));
        }

        if (!string.IsNullOrWhiteSpace(briefContext))
            sb.Append("- Brief alignment: " + briefContext);
    }

    private static void AppendTipAndTwistRationale(
        StringBuilder sb,
        StudioExplainStationSummary root,
        StudioExplainStationSummary tip,
        double washoutDeltaDeg,
        double tipChordMm,
        TipCornerState? tipState,
        string briefContext)
    {
        string cornerDesc = tipState is null
            ? "standard open tip"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"tip shape '{tipState.Shape}' with {(tipState.LeadingRadiusMeters ?? 0.0) * 1000.0:0.0} mm leading and {(tipState.TrailingRadiusMeters ?? 0.0) * 1000.0:0.0} mm trailing corner radii");

        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Tip and washout geometry: root twist {root.TwistDeg:+0.00;-0.00;0.00} deg to tip twist {tip.TwistDeg:+0.00;-0.00;0.00} deg (washout delta {washoutDeltaDeg:+0.00;-0.00;0.00} deg), tip chord {tipChordMm:0.0} mm, {cornerDesc}."));
        sb.AppendLine("- Stall and ventilation control: negative tip washout unloads the outer span so stall initiates gently inboard rather than dropping a wingtip during banked carves or tip breaches.");
        sb.Append("- Corner rounding: rounded leading and trailing tip corners soften the tip-vortex core rollup and reduce ventilation attachment when a wingtip pierces the free surface.");
        if (!string.IsNullOrWhiteSpace(briefContext))
        {
            sb.AppendLine();
            sb.Append("- Brief alignment: " + briefContext);
        }
    }

    private static void AppendStiffnessRationale(
        StringBuilder sb,
        StudioExplainStationSummary root,
        StudioExplainStationSummary tip,
        double spanMm,
        double aspectRatio,
        double rootBeamDepthMm,
        FoilReq2Document? foilReq)
    {
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Structural geometry driver: root chord {root.ChordMm:0.0} mm at {root.ThicknessPercent:0.0}% thickness gives {rootBeamDepthMm:0.0} mm physical root beam depth across a {spanMm:0} mm span (aspect ratio {aspectRatio:0.00}; tip thickness {tip.ThicknessPercent:0.0}%)."));
        sb.AppendLine("- Bending scaling: cantilever tip deflection grows with span cubed and drops with physical section depth cubed, so modest root chord or thickness increases yield large stiffness gains with minimal drag penalty.");
        if (foilReq?.Stiffness is { } st)
        {
            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"- Configured layup basis: {st.Construction.Replace('_', ' ')} construction using {st.Laminate} laminate."));
        }
        sb.Append("- Disclosure: " + StudioNarrativeBuilder.SizingOnlyDisclosureText);
    }

    private static void AppendHydroRationale(
        StringBuilder sb,
        StudioExplainStationSummary root,
        StudioExplainStationSummary tip,
        double areaCm2,
        double aspectRatio,
        double washoutDeltaDeg,
        FoilReq2Document? foilReq,
        string briefContext)
    {
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Lift and takeoff vs top-end speed: {areaCm2:0} cm2 projected area paired with {root.CamberPercent:0.00}% root camber ({root.ProfileId}) sets low-speed takeoff authority, while {aspectRatio:0.00} aspect ratio governs induced drag during glide."));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Cavitation and trim: {root.ThicknessPercent:0.0}% root / {tip.ThicknessPercent:0.0}% tip thickness and {washoutDeltaDeg:+0.00;-0.00;0.00} deg washout moderate peak upper-surface suction (-Cp) at high speed and keep pitch trim predictable across speed transitions."));
        if (foilReq is not null)
        {
            var objParts = foilReq.Objectives
                .Select(o => o.Quantity is not null
                    ? $"{o.Key.Replace('_', ' ')} ({o.Comparator ?? "~"} {o.Quantity.Format()})"
                    : o.Key.Replace('_', ' '))
                .ToArray();
            if (objParts.Length > 0)
                sb.AppendLine("- Active hydrodynamic objectives: " + string.Join(", ", objParts) + ".");
        }
        if (!string.IsNullOrWhiteSpace(briefContext))
            sb.Append("- Brief alignment: " + briefContext);
    }

    private static void AppendOverviewRationale(
        StringBuilder sb,
        IReadOnlyList<StudioExplainStationSummary> stations,
        double spanMm,
        double areaCm2,
        double aspectRatio,
        double taper,
        double midSweepDeg,
        double washoutDeltaDeg,
        double rootBeamDepthMm,
        TipCornerState? tipState,
        FoilReq2Document? foilReq,
        string briefContext)
    {
        var root = stations[0];
        var tip = stations[^1];
        string sectionLine = string.Equals(root.ProfileId, tip.ProfileId, StringComparison.OrdinalIgnoreCase)
            ? string.Create(CultureInfo.InvariantCulture, $"{root.Designation} ({root.ProfileId}, {root.ThicknessPercent:0.0}% thickness, {root.CamberPercent:0.00}% camber)")
            : string.Create(CultureInfo.InvariantCulture, $"{root.Designation} ({root.ProfileId}, {root.ThicknessPercent:0.0}% thickness) at root blending to {tip.Designation} ({tip.ProfileId}, {tip.ThicknessPercent:0.0}% thickness) at tip");

        sb.AppendLine("- Foil sections: " + sectionLine + ".");
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Planform and twist: {spanMm:0} mm span, {areaCm2:0} cm2 area, aspect ratio {aspectRatio:0.00}, taper {taper:0.00}, mid-chord sweep {midSweepDeg:+0.0;-0.0;0.0} deg, washout {washoutDeltaDeg:+0.00;-0.00;0.00} deg, tip shape '{tipState?.Shape ?? "open"}'."));
        sb.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"- Structural depth: {rootBeamDepthMm:0.0} mm physical root thickness supports bending and torsion resistance. {StudioNarrativeBuilder.SizingOnlyDisclosureText}"));
        if (!string.IsNullOrWhiteSpace(briefContext))
            sb.AppendLine("- Brief alignment: " + briefContext);
        sb.Append("- Focused queries: try '/explain the foil section choice', '/explain planform', '/explain tip washout', '/explain stiffness', or '/explain cavitation'.");
    }

    public static string DescribeBriefContext(FoilReq2Document? foilReq)
    {
        if (foilReq is null)
            return "";

        var parts = new List<string>
        {
            $"{foilReq.Brief.Discipline} ({foilReq.Brief.Skill})"
        };
        if (foilReq.Rider.Find("mass")?.Quantity is { } mass)
            parts.Add($"rider {mass.Format()}");
        if (foilReq.FindConstraint("max_span")?.Quantity is { } sp)
            parts.Add($"max span {sp.Format()}");
        if (foilReq.Rider.Find("foil_mass") is { } foil)
            parts.Add((foil.Tag.Rationale == "Upper limit" ? "foil mass limit " : "foil mass ") + foil.Quantity.Format());
        if (foilReq.Water is { TempTag.Kind: "@stated", Temp: { } temp })
            parts.Add($"water {WaterTemperatureText.Of(temp)}");
        if (foilReq.FindConstraint("target_area")?.Quantity is { } area)
            parts.Add($"area {area.Format()}");
        foreach (var ar in foilReq.Envelope.Where(c => c.Key == "target_ar" && c.Quantity != null))
            parts.Add($"AR {ar.Comparator} {ar.Quantity!.Format()}");
        foreach (var goal in foilReq.Objectives.Where(o => o.Key is "takeoff_speed" or "top_speed" && (o.Tag.Kind == "@stated" || o.Tag.Rationale?.StartsWith(StudioBriefExtractor.RangeEnd, StringComparison.Ordinal) == true)))
            if (goal.Quantity != null)
                parts.Add($"{goal.Key.Replace('_', ' ')} {goal.Comparator} {goal.Quantity.Format()}");
        if (foilReq.References.Count > 0)
        {
            string refs = string.Join(", ", foilReq.References.Select(r => SafeCleanToken(r.Name)));
            parts.Add($"conceptual inspiration traits ({refs})");
        }
        return "Tuned toward " + string.Join(", ", parts) + ".";
    }

    private static AuthoredAssignment? NearestAssignment(IReadOnlyList<AuthoredAssignment> assignments, double eta)
    {
        if (assignments.Count == 0)
            return null;
        AuthoredAssignment bestMatch = assignments[0];
        double minDiff = Math.Abs(assignments[0].Eta - eta);
        for (int i = 1; i < assignments.Count; i++)
        {
            double d = Math.Abs(assignments[i].Eta - eta);
            if (d < minDiff)
            {
                minDiff = d;
                bestMatch = assignments[i];
            }
        }
        return bestMatch;
    }

    private static (string Designation, string FamilyLabel) ResolveProfileMetadata(string profileId)
    {
        if (CatalogById.Value.TryGetValue(profileId, out var entry))
        {
            string fam = entry.Family switch
            {
                CatalogFamily.Hydrofoil => "hydrofoil CST",
                CatalogFamily.Eppler => "Eppler",
                CatalogFamily.Naca => "NACA",
                CatalogFamily.Speer => "Speer",
                CatalogFamily.MySections => "custom library",
                _ => "catalog"
            };
            return (SafeCleanToken(entry.Designation), fam);
        }
        return (SafeCleanToken(profileId), "custom");
    }

    private static string SafeCleanToken(string text) =>
        UpperIdHyphenDigit.Replace(text ?? "", "$1 $2");

    private static string ScrubCopy(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        string scrubbed = UpperIdHyphenDigit.Replace(text, "$1 $2");
        scrubbed = Regex.Replace(scrubbed, @"(?i)\boptimized\b", "tuned", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\bbest\b", "strongest", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\brecommended\b", "suggested", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\bvalidated\b", "checked", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\bcertified\b", "admitted", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\bcavitation-free\b", "low-cavitation-risk", RegexOptions.CultureInvariant);
        scrubbed = Regex.Replace(scrubbed, @"(?i)\bventilation-safe\b", "ventilation-resistant", RegexOptions.CultureInvariant);
        return scrubbed;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string n in needles)
        {
            if (haystack.Contains(n, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static double[] CreateUniformGrid(int count)
    {
        var grid = new double[count];
        for (int i = 0; i < count; i++)
            grid[i] = i / (double)(count - 1);
        return grid;
    }
}
