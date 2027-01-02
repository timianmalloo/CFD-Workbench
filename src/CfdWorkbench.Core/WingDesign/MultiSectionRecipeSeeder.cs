using System.Globalization;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// Deterministic multi-section 3D wing seeder emitting geometry-checked <c>foildsl "4.3"</c> (<c>FR-147</c>).
/// Zero <c>Math.Pow</c> (Ruling 157), zero <c>LINK</c> sections (<c>COMMIT-02</c>), zero file I/O (<c>STORE-SUBSET</c>).
/// </summary>
public static class MultiSectionRecipeSeeder
{
    public const double MinTeFloorMm = 0.40;
    public const double RootSparXMin = 0.30;
    public const double RootSparXMax = 0.38;

    public static MultiSectionSeedResult EmitFoilDsl(MultiSectionWingSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ValidateBasicBounds(spec);

        var catalog = Catalog.Load().ToDictionary(e => e.Id, StringComparer.Ordinal);
        var resolvedStations = ResolveAndValidateStations(spec.Stations, catalog, out var rootEntry);

        var mfg = EvaluateManufacturingFloor(spec, rootEntry);
        if (!mfg.MeetsTeFloor && (!spec.AllowThinTeOverride || string.IsNullOrWhiteSpace(spec.ThinTeOverrideReason)))
        {
            throw new ContractError(
                "WING-MFG-TE-FLOOR",
                string.Create(CultureInfo.InvariantCulture,
                    $"Trailing-edge thickness {mfg.MinTeThicknessMm:0.###} mm is below {MinTeFloorMm:0.00} mm floor (K3D-MFG-01). Set TeThicknessMm >= 0.40 or provide explicit Flagged override."));
        }
        // The thickness is the one that was asked for. Nothing measures the edge of the emitted wing (Ruling 417 D9).
        string mfgProvenance = mfg.MeetsTeFloor ? "Declared, not measured" : "Flagged";

        var corners = new TipCorners(spec.CornerLeMeters ?? 0.0, spec.CornerTeMeters ?? 0.0, false);
        if (!double.IsFinite(corners.Leading) || !double.IsFinite(corners.Trailing) || corners.Leading < 0.0 || corners.Trailing < 0.0)
            throw new ContractError("DSL-UNIT", "Tip corner radii must be finite and >= 0.");

        double halfSpan = spec.SpanMeters * 0.5;
        double taper = spec.TipChordMeters / spec.RootChordMeters;

        // 7-CV degree-3 tip-clustered planform rails: P1.y == P0.y preserves root_mirror G1 symmetry for sweep and taper.
        var (railKnots, railX) = TipClusteredChannel(7);
        double tanSweep = spec.SweepQuarterChordDeg == 0.0
            ? 0.0
            : Math.Tan(spec.SweepQuarterChordDeg * PlacementRule.RadiansPerDegree);

        var g = BuildOutlineChords(spec.PlanformOutline, railX, taper);
        var lead = new double[railX.Length];
        var trail = new double[railX.Length];
        double x1 = railX[1];
        double denomSweep = 1.0 - x1;
        bool straightMedian = spec.PlanformOutline == PlanformOutline.StraightMedian && Math.Abs(spec.SweepQuarterChordDeg) < 1e-6;
        bool inflectedTip = spec.PlanformOutline is PlanformOutline.SweptInflectedSurf or PlanformOutline.MoustacheSurf;
        for (int i = 0; i < railX.Length; i++)
        {
            double chord = spec.RootChordMeters * g[i];
            double sweepFrac = i <= 1 ? 0.0 : (railX[i] - x1) / denomSweep;
            double inflectionOffset = 0.0;
            if (inflectedTip && sweepFrac > 0.72)
            {
                // Subtle outer-tip leading-edge inflection ("tip fence /moustache inflection") reducing tip pitch moment and breach air path.
                double u = (sweepFrac - 0.72) / 0.28;
                inflectionOffset = -0.10 * spec.RootChordMeters * taper * u * u;
            }
            double anchor = straightMedian ? 0.32 : 0.25;
            double le = spec.RootChordMeters * (1.0 - g[i]) * anchor + halfSpan * sweepFrac * tanSweep + inflectionOffset;
            lead[i] = le;
            trail[i] = le + chord;
        }

        // This outline has edges and a tip of its own; the tip chord and the sweep of the spec only describe it.
        bool shearedEllipse = spec.PlanformOutline == PlanformOutline.ShearedEllipse;
        if (shearedEllipse) (railKnots, railX, lead, trail) = ShearedEllipse.Rails(spec.RootChordMeters);

        // 10-CV degree-3 tip-clustered channels for dihedral, twist, and spanwise thickness (P1.y == P0.y).
        var (channelKnots, channelX) = TipClusteredChannel(10);
        var (archKnots, archX, dihedral) = spec.ArchFamily == ArchFamily.CrestedGull ? WingArch.GullChannel(halfSpan) : (channelKnots, channelX, BuildArchChannel(spec.ArchFamily, spec.ArchAngleDeg, halfSpan, channelX));
        var twist = SmoothRootChannel(channelX, spec.WashoutDeg);
        var thickness = BuildThicknessChannel(channelX, resolvedStations);

        // Deduplicate profiles {} blocks when multiple stations share one catalog profile ID (FoilSource.cs:1976-1988).
        var dedupIds = new List<string>();
        var seenProfiles = new HashSet<string>(StringComparer.Ordinal);
        var profileBlocks = new List<string>();
        foreach (var st in resolvedStations)
        {
            if (seenProfiles.Add(st.Entry.Id))
            {
                dedupIds.Add(st.Entry.Id);
                string datText = FoilSource.Utf8.GetString(st.Entry.Coordinates!);
                profileBlocks.Add(BuildIndentedProfileBlock(st.Entry.Id, datText, "gen:" + st.Entry.Id));
            }
        }

        var sectionClauses = resolvedStations.Select(st =>
        {
            string stationToken = st.Eta == 0.0
                ? "root"
                : st.Eta == 1.0
                    ? "tip"
                    : FoilSource.ExactDecimal(Math.Round(st.Eta * 100.0, 6)) + "%";
            return $"at {stationToken} profile {Jcs.Quote(st.Entry.Id)}";
        });

        string safeName = spec.WingName.Replace("\"", "", StringComparison.Ordinal).Trim();
        if (safeName.Length == 0) safeName = "Multi-Section Wing";

        bool roundedTip = string.Equals(spec.TipStyle, "rounded", StringComparison.OrdinalIgnoreCase);
        string tipClause;
        if (roundedTip)
        {
            double ratio = spec.TipCapRatio ?? TipCapMath.DefaultCapRatio;
            if (!double.IsFinite(ratio) || ratio < TipCapMath.MinCapRatio || ratio > TipCapMath.MaxCapRatio)
                throw new ContractError("DSL-RANGE", $"Tip cap ratio must be in [{TipCapMath.MinCapRatio}, {TipCapMath.MaxCapRatio}].");
            tipClause = "  tip rounded " + FoilSource.ExactDecimal(ratio) + "\n";
        }
        else
        {
            tipClause = "  tip open\n";
        }

        string Text(TipCorners with) =>
            "foildsl \"4.3\"\n" +
            $"foil {Jcs.Quote(safeName)} {{\n" +
            "  units m\n" +
            "  half_span " + FoilSource.ExactDecimal(halfSpan) + " m\n" +
            "  evaluator \"cfdw-cv\" \"2\"\n" +
            "  symmetry mirror_y\n" +
            "  planform {\n" +
            "    leading cv { " + ChannelText(3, railKnots, railX, lead) + " }\n" +
            "    trailing cv { " + ChannelText(3, railKnots, railX, trail) + " }\n" +
            (with.IsSharp ? "" : "    " + FoilSource.CornersClause(with, 0) + "\n") +
            "  }\n" +
            "  dihedral cv { " + ChannelText(3, archKnots, archX, dihedral) + " }\n" +
            "  twist cv { " + ChannelText(3, channelKnots, channelX, twist) + " }\n" +
            "  thickness cv { " + ChannelText(3, channelKnots, channelX, thickness) + " }\n" +
            "  profiles {\n" +
            string.Join("\n", profileBlocks) + "\n" +
            "  }\n" +
            "  sections { " + string.Join(" ", sectionClauses) + " }\n" +
            tipClause +
            "}\n";

        if (shearedEllipse && FoilSource.Parse(FoilSource.Utf8.GetBytes(Text(TipCorners.None))) is { Definition: { } sharp }) corners = ShearedEllipse.CornersOf(sharp, spec.RootChordMeters, corners.Leading, corners.Trailing);
        if (spec.TurnsTip && !shearedEllipse)
        {
            bool ownRadii = !corners.IsSharp;
            var (drawnLead, drawnTrail) = (lead, trail);
            foreach (var edges in TipTurn.Edges(spec.PlanformOutline, railX, drawnLead, drawnTrail, halfSpan, spec.LeastTipChordMeters ?? 0))
            {
                (lead, trail) = edges;
                // Radii that a person states are theirs; what does not fit is refused below, by name.
                if (ownRadii) break;
                corners = new(0, 0, true);
                if (FoilSource.Parse(FoilSource.Utf8.GetBytes(Text(TipCorners.None))).Definition is { } open && TipCornerMath.TryEffective(open with { Corners = corners }) is not null) break;
                corners = TipCorners.None;
            }
        }
        byte[] bytes = FoilSource.Utf8.GetBytes(Text(corners));
        var parsed = FoilSource.Parse(bytes);
        if (!parsed.IsParsed)
        {
            string code = parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-INVALID";
            throw new ContractError(code, $"Multi-section FoilDSL parse failed ({code}).");
        }
        var assessment = Geometry.Assess(parsed);
        if (assessment.Status != GeometryStatus.Certified || parsed.SurfaceHash is null)
            throw new ContractError(assessment.Code ?? "GEOMETRY-NOT-CERTIFIED", assessment.Reason ?? "Emitted wing failed geometry certification.");

        var estimates = WingEstimates.From(bytes, "seed", 0);
        string sourceBlake3 = Identity.Blake3(bytes);

        return new MultiSectionSeedResult(
            FoilDslBytes: bytes,
            SourceBlake3: sourceBlake3,
            SurfaceHash: parsed.SurfaceHash,
            AreaSquareMeters: estimates.AreaSquareMeters,
            AspectRatio: estimates.AspectRatio,
            ManufacturingCheck: mfg,
            ManufacturingProvenance: mfgProvenance,
            DeduplicatedProfileIds: dedupIds);
    }

    private static void ValidateBasicBounds(MultiSectionWingSpec spec)
    {
        if (!double.IsFinite(spec.SpanMeters) || spec.SpanMeters < RecipeSeeder.MinSpanMeters || spec.SpanMeters > RecipeSeeder.MaxSpanMeters)
            throw new ContractError("WING-STATION-INVALID", "SpanMeters must be finite in [0.10, 5.00] m.");
        if (!double.IsFinite(spec.RootChordMeters) || spec.RootChordMeters < RecipeSeeder.MinRootChordMeters || spec.RootChordMeters > RecipeSeeder.MaxRootChordMeters)
            throw new ContractError("WING-STATION-INVALID", "RootChordMeters must be finite in [0.02, 1.00] m.");
        if (!double.IsFinite(spec.TipChordMeters) || spec.TipChordMeters <= 0.0 || spec.TipChordMeters > spec.RootChordMeters)
            throw new ContractError("WING-STATION-INVALID", "TipChordMeters must be positive and <= RootChordMeters.");
        if (!TipChord.Meets(spec.TipChordMeters, spec.RootChordMeters))
            throw new ContractError(TipChord.RefusalCode, TipChord.TypedRefusalReason(spec.RootChordMeters));
        if (!double.IsFinite(spec.ArchAngleDeg) || spec.ArchAngleDeg < -25.0 || spec.ArchAngleDeg > 25.0)
            throw new ContractError("WING-STATION-INVALID", "ArchAngleDeg must be finite in [-25, 25] deg.");
        if (!double.IsFinite(spec.SweepQuarterChordDeg) || spec.SweepQuarterChordDeg < -25.0 || spec.SweepQuarterChordDeg > 35.0)
            throw new ContractError("WING-STATION-INVALID", "SweepQuarterChordDeg must be finite in [-25, 35] deg.");
        if (!double.IsFinite(spec.WashoutDeg) || spec.WashoutDeg < -12.0 || spec.WashoutDeg > 10.0)
            throw new ContractError("WING-STATION-INVALID", "WashoutDeg must be finite in [-12, 10] deg.");
        if (!double.IsFinite(spec.TeThicknessMm) || spec.TeThicknessMm <= 0.0 || spec.TeThicknessMm > 10.0)
            throw new ContractError("WING-STATION-INVALID", "TeThicknessMm must be finite in (0, 10] mm.");
    }

    private sealed record ResolvedStation(double Eta, CatalogEntry Entry, double ThicknessRatio);

    private static List<ResolvedStation> ResolveAndValidateStations(
        IReadOnlyList<SpanStationSpec> stations,
        IReadOnlyDictionary<string, CatalogEntry> catalog,
        out CatalogEntry rootEntry)
    {
        if (stations is null || stations.Count < 2 || stations.Count > 4)
            throw new ContractError("WING-STATION-INVALID", "Stations must define 2 to 4 spanwise stations including root and tip.");

        var resolved = new List<ResolvedStation>(stations.Count);
        foreach (var st in stations)
        {
            if (st is null) throw new ContractError("WING-STATION-INVALID", "Station entry cannot be null.");
            double eta = ParseEta(st);
            if (!double.IsFinite(eta) || eta < 0.0 || eta > 1.0)
                throw new ContractError("WING-STATION-INVALID", $"Station '{st.StationLabel}' eta must be in [0, 1].");
            if (!double.IsFinite(st.ThicknessRatio) || st.ThicknessRatio < 0.04 || st.ThicknessRatio > 0.25)
                throw new ContractError("WING-STATION-INVALID", $"Station '{st.StationLabel}' thickness ratio must be in [0.04, 0.25].");

            if (string.IsNullOrWhiteSpace(st.ProfileId) || !catalog.TryGetValue(st.ProfileId.Trim(), out var entry))
                throw new ContractError("CAT-UNAVAILABLE", $"Profile '{st.ProfileId}' is not in the catalog.");
            if (entry.Class == AdmissionClass.Link)
                throw new ContractError("WING-CATALOG-LINK-FORBIDDEN", $"Cite-only LINK profile '{entry.Id}' cannot be copied or seeded (COMMIT-02).");
            if (entry.Class != AdmissionClass.Gen || entry.DisabledReason is not null || entry.Coordinates is null)
                throw new ContractError("CAT-UNAVAILABLE", $"Profile '{entry.Id}' is not an active Gen catalog entry.");

            resolved.Add(new ResolvedStation(eta, entry, st.ThicknessRatio));
        }

        if (Math.Abs(resolved[0].Eta) > 1e-9 || Math.Abs(resolved[^1].Eta - 1.0) > 1e-9)
            throw new ContractError("WING-STATION-INVALID", "Stations must start at root (eta = 0) and end at tip (eta = 1).");

        for (int i = 1; i < resolved.Count; i++)
        {
            if (resolved[i].Eta <= resolved[i - 1].Eta + 1e-6)
                throw new ContractError("WING-STATION-INVALID", "Stations must have strictly increasing spanwise eta.");
        }

        rootEntry = resolved[0].Entry;
        return resolved;
    }

    private static double ParseEta(SpanStationSpec st)
    {
        if (st.EtaOverride.HasValue)
            return st.EtaOverride.Value;

        string label = (st.StationLabel ?? "").Trim();
        if (string.Equals(label, "root", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(label, "center", StringComparison.OrdinalIgnoreCase))
            return 0.0;
        if (string.Equals(label, "tip", StringComparison.OrdinalIgnoreCase))
            return 1.0;
        if (label.EndsWith('%') && double.TryParse(label[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
            return pct * 0.01;
        throw new ContractError("WING-STATION-INVALID", $"Invalid station label '{st.StationLabel}'.");
    }

    private static ManufacturingFloorCheck EvaluateManufacturingFloor(MultiSectionWingSpec spec, CatalogEntry rootEntry)
    {
        double rootXMaxT = MeasureRootMaxThicknessLocation(rootEntry.Coordinates!);
        bool sparOk = rootXMaxT is >= RootSparXMin and <= RootSparXMax;
        string sparNote = sparOk
            ? string.Create(CultureInfo.InvariantCulture, $"Root x(t_max) = {rootXMaxT * 100.0:0.0}% c sits inside the 30-38% c spar/bolt zone (K3D-MFG-01).")
            : string.Create(CultureInfo.InvariantCulture, $"Advisory: root x(t_max) = {rootXMaxT * 100.0:0.0}% c lies outside the 30-38% c spar/bolt zone (K3D-MFG-01).");

        return new ManufacturingFloorCheck(
            MinTeThicknessMm: spec.TeThicknessMm,
            RequiredTeFloorMm: MinTeFloorMm,
            MeetsTeFloor: spec.TeThicknessMm >= MinTeFloorMm - 1e-9,
            RootXMaxThickness: rootXMaxT,
            RootSparZoneOk: sparOk,
            RootSparNote: sparNote);
    }

    private static double MeasureRootMaxThicknessLocation(byte[] datBytes)
    {
        var parsed = DatImport.Parse(datBytes);
        double maxT = -1.0;
        double xMaxT = 0.0;
        for (int i = 0; i < parsed.Upper.Count && i < parsed.Lower.Count; i++)
        {
            double t = parsed.Upper[i].Y - parsed.Lower[i].Y;
            if (t > maxT)
            {
                maxT = t;
                xMaxT = 0.5 * (parsed.Upper[i].X + parsed.Lower[i].X);
            }
        }
        return xMaxT;
    }

    private static double[] BuildOutlineChords(PlanformOutline outline, double[] x, double taper)
    {
        var g = new double[x.Length];
        g[0] = 1.0;
        g[1] = 1.0; // root_mirror G1 symmetry: P1.y == P0.y
        double x1 = x[1];
        double denom = 1.0 - x1;
        for (int i = 2; i < x.Length - 1; i++)
        {
            double t = (x[i] - x1) / denom;
            double ell = Math.Sqrt(Math.Max(0.0, 1.0 - t * t));
            double factor = outline switch
            {
                PlanformOutline.Tapered => 1.0 - t,
                PlanformOutline.Elliptical => ell,
                // Prandtl bell-shifted outline: (1 - t)^(3/2) via repeated mul + sqrt (zero Math.Pow, Ruling 157).
                PlanformOutline.Bell => (1.0 - t) * Math.Sqrt(Math.Max(0.0, 1.0 - t)),
                // High-AR reflex glider (AR 14 class): fuller mid-chord plateau tapering cleanly near outer 22% span.
                PlanformOutline.ReflexHighAspect => 0.68 * ell + 0.32 * (1.0 - t * t),
                // Rear-balanced high-camber low-sweep glider (AR 10.6-12 class): sustained mid-span chord for low stall speed.
                PlanformOutline.LowSweepHighCamber => Math.Sqrt(Math.Max(0.0, 1.0 - 0.90 * t * t)) * (1.0 - 0.12 * t * t),
                // Swept inflected surf carver (AR 8.1-8.8 class): progressive surf taper with inflected tip fence retention.
                PlanformOutline.SweptInflectedSurf => (1.0 - 0.72 * t * t - 0.28 * t * t * t),
                // Straight-median high-speed/surf outline: symmetric elliptical-parabolic chord decay along zero-sweep median.
                PlanformOutline.StraightMedian => 0.58 * ell + 0.42 * (1.0 - t),
                // Moustache compound-arch pocket wave carver: fuller inner third transitioning to agile surf tip.
                PlanformOutline.MoustacheSurf => (1.0 - t) * (0.42 + 0.58 * Math.Sqrt(Math.Max(0.0, 1.0 - t))),
                _ => 1.0 - t
            };
            g[i] = taper + (1.0 - taper) * Math.Clamp(factor, 0.0, 1.0);
        }
        g[^1] = taper;
        return g;
    }

    private static double[] BuildArchChannel(ArchFamily arch, double angleDeg, double halfSpan, double[] x)
    {
        double mag = Math.Abs(angleDeg);
        if (arch == ArchFamily.Flat || mag < 1e-12)
            return new double[x.Length];

        double signedDeg = arch switch
        {
            ArchFamily.Dihedral => mag,
            ArchFamily.Anhedral => -mag,
            ArchFamily.Gull => -mag,
            ArchFamily.Moustache => -mag,
            _ => angleDeg
        };
        double tipZ = halfSpan * Math.Tan(signedDeg * PlacementRule.RadiansPerDegree);

        if (arch == ArchFamily.Moustache)
        {
            // Compound W / Moustache arch: G1-flat root rising gently to +28% |tipZ| around eta ~ 0.34,
            // then inflecting smoothly downward into outer anhedral droop (tipZ < 0) at the wingtip.
            var ym = new double[x.Length];
            double absTip = Math.Abs(tipZ);
            double x1 = x[1];
            double denom = 1.0 - x1;
            for (int i = 2; i < x.Length; i++)
            {
                double t = (x[i] - x1) / denom;
                double hump = 1.85 * absTip * t * t * (1.0 - t) * (1.0 - t);
                double droop = tipZ * t * t * t;
                ym[i] = hump + droop;
            }
            ym[^1] = tipZ;
            return ym;
        }

        if (arch != ArchFamily.Gull)
            return SmoothRootChannel(x, tipZ);

        // Gull arch: flat 0..30%, then smooth progressive outer anhedral 30..100%.
        var y = new double[x.Length];
        const double knee = 0.30;
        for (int i = 0; i < x.Length; i++)
        {
            if (x[i] <= knee) continue;
            double t = (x[i] - knee) / (1.0 - knee);
            y[i] = tipZ * t * t;
        }
        y[^1] = tipZ;
        return y;
    }

    private static string BuildIndentedProfileBlock(string profileId, string datText, string provenance)
    {
        var parsedDat = DatImport.Parse(FoilSource.Utf8.GetBytes(datText));
        var fitted = DatImport.Fit(parsedDat, profileId);
        string profileBlock = fitted.ProfileBlock.Replace(
            "provenance " + Jcs.Quote(fitted.Provenance),
            "provenance " + Jcs.Quote(provenance),
            StringComparison.Ordinal);
        return string.Join("\n", profileBlock.Split('\n').Select(line => "    " + line));
    }

    private static (double[] Knots, double[] X) TipClusteredChannel(int count)
    {
        const int degree = 3;
        int interior = count - degree - 1;
        var knots = new double[count + degree + 1];
        for (int i = 0; i <= degree; i++) knots[i] = 0;
        for (int i = 1; i <= interior; i++)
        {
            double fraction = (double)i / (interior + 1);
            double oneMinus = 1.0 - fraction;
            double remaining = oneMinus * oneMinus * oneMinus; // zero Math.Pow (Ruling 157)
            knots[degree + i] = 1.0 - remaining;
        }
        for (int i = knots.Length - degree - 1; i < knots.Length; i++) knots[i] = 1;
        var x = new double[count];
        for (int i = 0; i < count; i++)
            x[i] = (knots[i + 1] + knots[i + 2] + knots[i + 3]) / 3.0;
        return (knots, x);
    }

    private static double[] SmoothRootChannel(double[] x, double tipValue)
    {
        var y = new double[x.Length];
        if (tipValue == 0.0) return y;
        double x1 = x[1];
        double denom = 1.0 - x1;
        for (int i = 2; i < x.Length; i++)
        {
            double t = (x[i] - x1) / denom;
            y[i] = tipValue * t * t;
        }
        y[^1] = tipValue;
        return y;
    }

    private static double[] BuildThicknessChannel(double[] x, IReadOnlyList<ResolvedStation> stations)
    {
        var y = new double[x.Length];
        y[0] = stations[0].ThicknessRatio;
        y[1] = stations[0].ThicknessRatio; // root_mirror G1 symmetry: P1.y == P0.y
        for (int i = 2; i < x.Length - 1; i++)
            y[i] = InterpolateStations(stations, x[i]);
        y[^1] = stations[^1].ThicknessRatio;
        return y;
    }

    private static double InterpolateStations(IReadOnlyList<ResolvedStation> stations, double eta)
    {
        if (eta <= stations[0].Eta) return stations[0].ThicknessRatio;
        if (eta >= stations[^1].Eta) return stations[^1].ThicknessRatio;
        for (int i = 1; i < stations.Count; i++)
        {
            if (eta <= stations[i].Eta)
            {
                double t = (eta - stations[i - 1].Eta) / (stations[i].Eta - stations[i - 1].Eta);
                // Smoothstep (3t^2 - 2t^3) for C1 station blending without Math.Pow.
                double s = t * t * (3.0 - 2.0 * t);
                return stations[i - 1].ThicknessRatio + (stations[i].ThicknessRatio - stations[i - 1].ThicknessRatio) * s;
            }
        }
        return stations[^1].ThicknessRatio;
    }

    private static string ChannelText(int degree, double[] knots, double[] x, double[] y)
    {
        string knotText = string.Join(", ", knots.Select(v => FoilSource.ExactDecimal(v)));
        string points = string.Join(", ", x.Zip(y, (a, b) => "(" + FoilSource.ExactDecimal(a) + ", " + FoilSource.ExactDecimal(b) + ")"));
        string ids = string.Join(", ", Enumerable.Range(0, x.Length).Select(i => "\"cv-" + i.ToString(CultureInfo.InvariantCulture) + "\""));
        return "degree " + degree.ToString(CultureInfo.InvariantCulture) + " knots [" + knotText + "] points [" + points + "] ids [" + ids + "]";
    }
}
