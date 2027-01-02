using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// Pure deterministic operating-envelope brief compiler (<c>FR-148</c>) in the brief's own water; ITTC 15 °C standard
/// seawater when the request names none (<c>FR-199</c>).
/// </summary>
public static class WingBriefCompiler
{
    public const double AdmittedReMin = 50_000.0;
    public const double AdmittedReMax = 1_000_000.0;
    public const double StandardTeFloorMm = 0.40;
    public const double DefaultWorkedTaper = 0.35;

    public static WingDesignBrief Compile(WingBriefRequest request)
    {
        var sw = Stopwatch.StartNew();
        ArgumentNullException.ThrowIfNull(request);

        PurposeResolution resolution;
        try
        {
            resolution = DisciplinePresets.ResolvePurpose(request.Discipline);
        }
        catch (ContractError ex)
        {
            throw new ContractError("WING-BRIEF-INVALID", ex.Reason ?? $"Unknown discipline '{request.Discipline}'.");
        }

        var preset = resolution.Preset;

        double loadN;
        if (request.LoadN.HasValue && request.MassKg.HasValue)
            throw new ContractError("WING-BRIEF-INVALID", "Specify either --load-n or --mass-kg, not both.");

        if (request.LoadN.HasValue)
        {
            loadN = request.LoadN.Value;
            if (!double.IsFinite(loadN) || loadN <= 0.0 || loadN > 50_000.0)
                throw new ContractError("WING-BRIEF-INVALID", "Field --load-n must be finite in (0, 50000] N.");
        }
        else if (request.MassKg.HasValue)
        {
            double mass = request.MassKg.Value;
            double kit = request.KitKg ?? 0.0;
            if (!double.IsFinite(mass) || mass <= 0.0 || mass > 500.0)
                throw new ContractError("WING-BRIEF-INVALID", "Field --mass-kg must be finite in (0, 500] kg.");
            if (!double.IsFinite(kit) || kit < 0.0 || kit > 500.0)
                throw new ContractError("WING-BRIEF-INVALID", "Field --kit-kg must be finite in [0, 500] kg.");
            loadN = (mass + kit) * GoalStateVersion.StandardGravity;
        }
        else
        {
            loadN = preset.DefaultFrontWingLoadN;
        }

        double depthM = request.DepthM ?? preset.DefaultHRefMeters;
        if (!double.IsFinite(depthM) || depthM <= 0.0 || depthM > 20.0)
            throw new ContractError("WING-BRIEF-INVALID", "Field --depth-m must be finite in (0, 20] m.");

        double maxSpanM = request.MaxSpanM ?? preset.MaxSpanMeters;
        if (!double.IsFinite(maxSpanM) || maxSpanM < RecipeSeeder.MinSpanMeters || maxSpanM > RecipeSeeder.MaxSpanMeters)
            throw new ContractError("WING-BRIEF-INVALID", "Field --max-span-m must be finite in [0.10, 5.00] m.");

        double targetAreaM2 = request.TargetAreaM2 ?? preset.TargetAreaSquareMeters;
        if (!double.IsFinite(targetAreaM2) || targetAreaM2 < 0.005 || targetAreaM2 > 2.0)
            throw new ContractError("WING-BRIEF-INVALID", "Field targetAreaM2 (--area-cm2) must be finite in [50, 20000] cm2.");

        double? fuselageMm = request.FuselageMm;
        if (fuselageMm.HasValue && (!double.IsFinite(fuselageMm.Value) || fuselageMm.Value < 200.0 || fuselageMm.Value > 2000.0))
            throw new ContractError("WING-BRIEF-INVALID", "Field --fuselage-mm must be finite in [200, 2000] mm.");

        double teFloorMm = request.TeFloorMm;
        if (!double.IsFinite(teFloorMm) || teFloorMm <= 0.0 || teFloorMm > 10.0)
            throw new ContractError("WING-BRIEF-INVALID", "Field --te-floor-mm must be finite in (0, 10] mm.");

        if (teFloorMm < StandardTeFloorMm && (!request.AllowThinTeOverride || string.IsNullOrWhiteSpace(request.ThinTeOverrideReason)))
        {
            throw new ContractError(
                "WING-MFG-TE-FLOOR",
                string.Create(CultureInfo.InvariantCulture,
                    $"Trailing-edge floor {teFloorMm:0.###} mm is below {StandardTeFloorMm:0.00} mm (K3D-MFG-01). Raise --te-floor-mm to >= 0.40 or pass --allow-thin-te <reason>."));
        }

        double taper = request.Taper ?? DefaultWorkedTaper;
        if (!double.IsFinite(taper) || taper < RecipeSeeder.MinTaper || taper > RecipeSeeder.MaxTaper)
            throw new ContractError("WING-BRIEF-INVALID", "Field --taper must be finite in [0.02, 1.00].");

        if (request.SpeedsKn is null || request.SpeedsKn.Count == 0)
            throw new ContractError("WING-BRIEF-INVALID", "Field --speeds-kn requires at least one positive speed in knots.");

        for (int i = 0; i < request.SpeedsKn.Count; i++)
        {
            double vKn = request.SpeedsKn[i];
            if (!double.IsFinite(vKn) || vKn <= 0.0 || vKn > 100.0)
                throw new ContractError("WING-BRIEF-INVALID", "Each speed in --speeds-kn must be finite in (0, 100] kn.");
            if (i > 0 && vKn <= request.SpeedsKn[i - 1])
                throw new ContractError("WING-BRIEF-INVALID", "Field --speeds-kn must be strictly ascending.");
        }

        double aspectRatio = (maxSpanM * maxSpanM) / targetAreaM2;
        double kappa = RecipeSeeder.Kappa(taper);
        double rootChordM = targetAreaM2 / (maxSpanM * kappa);
        double tipChordM = rootChordM * taper;

        WaterRecord water = request.Water ?? DisciplinePresets.DefaultSaltWater15C;
        if (!double.IsFinite(water.Rho) || water.Rho <= 0.0 || !double.IsFinite(water.Nu) || water.Nu <= 0.0 ||
            !double.IsFinite(water.Pv) || water.Pv <= 0.0 || water.TableHash != DisciplinePresets.IttcTableHash)
            throw new ContractError("WING-BRIEF-INVALID", "The brief's water must be a record from the bundled ITTC table.");
        double deltaP = DisciplinePresets.StandardAtmospherePa + water.Rho * GoalStateVersion.StandardGravity * depthM - water.Pv;

        var targets = new List<WingOperatingTarget>(request.SpeedsKn.Count);
        var warnings = new List<WingBriefWarning>();
        bool allInside = true;

        foreach (double speedKn in request.SpeedsKn)
        {
            double speedMps = speedKn * DisciplinePresets.KnotsToMps;
            double q = 0.5 * water.Rho * speedMps * speedMps;
            double sigma = deltaP / q;
            double clReq = loadN / (q * targetAreaM2);
            double reRoot = speedMps * rootChordM / water.Nu;
            double reTip = speedMps * tipChordM / water.Nu;

            var pointWarnings = new List<string>();
            bool inside = true;
            if (reTip < AdmittedReMin)
            {
                inside = false;
                allInside = false;
                pointWarnings.Add("ReBelowAdmittedMin");
                warnings.Add(new WingBriefWarning(
                    "ReBelowAdmittedMin",
                    string.Create(CultureInfo.InvariantCulture,
                        $"At {speedKn:0.##} kn, estimated tip Reynolds {reTip:0} is below admitted lower bound {AdmittedReMin:0}."),
                    speedKn,
                    reTip,
                    AdmittedReMin));
            }
            if (reRoot > AdmittedReMax)
            {
                inside = false;
                allInside = false;
                pointWarnings.Add("ReAboveAdmittedMax");
                warnings.Add(new WingBriefWarning(
                    "ReAboveAdmittedMax",
                    string.Create(CultureInfo.InvariantCulture,
                        $"At {speedKn:0.##} kn, estimated root Reynolds {reRoot:0} exceeds admitted upper bound {AdmittedReMax:0}."),
                    speedKn,
                    reRoot,
                    AdmittedReMax));
            }

            targets.Add(new WingOperatingTarget(
                SpeedKn: speedKn,
                SpeedMps: speedMps,
                DynamicPressurePa: q,
                CavitationNumberSigma: sigma,
                RequiredCl: clReq,
                EstimatedReRoot: reRoot,
                EstimatedReTip: reTip,
                InsideAdmittedReBracket: inside,
                Warnings: pointWarnings));
        }

        string trimProv = fuselageMm.HasValue ? "Inferred (K3D-SEC-08)" : "not applied";

        string briefHash = ComputeBriefBlake3(
            resolution.NormalizedPurpose,
            loadN,
            depthM,
            maxSpanM,
            targetAreaM2,
            taper,
            fuselageMm,
            teFloorMm,
            request.AllowThinTeOverride,
            request.ThinTeOverrideReason,
            targets,
            water);

        string? normalizedRawPrompt = string.IsNullOrWhiteSpace(request.RawUserPrompt)
            ? null
            : request.RawUserPrompt;

        double? targetWashoutDeg = request.TargetWashoutDeg is { } tw && double.IsFinite(tw)
            ? Math.Clamp(Math.Round(tw, 2), -6.0, 2.0)
            : null;
        double? targetRootTcPct = request.TargetRootThicknessPercent is { } rtc && double.IsFinite(rtc)
            ? Math.Clamp(Math.Round(rtc, 2), 6.0, 18.0)
            : null;

        sw.Stop();
        return new WingDesignBrief(
            SchemaVersion: WingReportModels.CurrentSchemaVersion,
            ArtifactKind: WingReportModels.BriefArtifactKind,
            BriefBlake3: briefHash,
            Discipline: resolution.NormalizedPurpose,
            LoadN: loadN,
            DepthM: depthM,
            MaxSpanM: maxSpanM,
            TargetAreaM2: targetAreaM2,
            AspectRatio: aspectRatio,
            EstimatedRootChordM: rootChordM,
            EstimatedTipChordM: tipChordM,
            EstimatedTaper: taper,
            FuselageLengthMm: fuselageMm,
            FuselageTrimProvenance: trimProv,
            TeFloorMm: teFloorMm,
            AllowThinTeOverride: request.AllowThinTeOverride,
            ThinTeOverrideReason: request.AllowThinTeOverride ? request.ThinTeOverrideReason?.Trim() : null,
            Water: water,
            OperatingTargets: targets,
            InsideAdmittedReBracket: allInside,
            Warnings: warnings,
            WallMs: sw.Elapsed.TotalMilliseconds,
            RawUserPrompt: normalizedRawPrompt,
            TargetWashoutDeg: targetWashoutDeg,
            TargetRootThicknessPercent: targetRootTcPct) { StatedSpeedsKn = request.StatedSpeedsKn, StatedSpeedRangeKn = request.StatedSpeedRangeKn, StatedCruiseRangeKn = request.StatedCruiseRangeKn,
                StatedLimits = request.StatedLimits, FlagLimits = request.FlagLimits, StatedRounding = request.StatedRounding, RequiredSpeedsKn = request.RequiredSpeedsKn };
    }

    private static string ComputeBriefBlake3(
        string discipline,
        double loadN,
        double depthM,
        double maxSpanM,
        double targetAreaM2,
        double taper,
        double? fuselageMm,
        double teFloorMm,
        bool allowThinTeOverride,
        string? thinTeOverrideReason,
        IReadOnlyList<WingOperatingTarget> targets,
        WaterRecord water)
    {
        var payload = new Dictionary<string, object?>
        {
            ["schemaVersion"] = WingReportModels.CurrentSchemaVersion,
            ["artifactKind"] = WingReportModels.BriefArtifactKind,
            ["discipline"] = discipline,
            ["loadN"] = loadN,
            ["depthM"] = depthM,
            ["maxSpanM"] = maxSpanM,
            ["targetAreaM2"] = targetAreaM2,
            ["taper"] = taper,
            ["fuselageMm"] = fuselageMm,
            ["teFloorMm"] = teFloorMm,
            ["allowThinTeOverride"] = allowThinTeOverride,
            ["thinTeOverrideReason"] = allowThinTeOverride ? thinTeOverrideReason?.Trim() : null,
            ["speedsKn"] = targets.Select(t => (object)t.SpeedKn).ToList()
        };
        // The default water adds nothing, so a brief stored before FR-199 keeps its hash.
        if (water != DisciplinePresets.DefaultSaltWater15C)
            payload["water"] = new Dictionary<string, object?>
            {
                ["temperatureC"] = water.TemperatureC, ["salinityGPerKg"] = water.SalinityGPerKg,
                ["rho"] = water.Rho, ["nu"] = water.Nu, ["pv"] = water.Pv, ["tableHash"] = water.TableHash
            };
        return Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(payload)));
    }
}
