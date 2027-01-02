using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// CFD Studio v2 Wave 2A: the ParaView-free flow extractor, the 1 Hz in-situ streamer and the Studio orchestrator, driven
/// by a synthetic OpenFOAM postProcessing tree written to a temporary case directory (never the repository).
/// </summary>
internal static class StudioAnalysisTests
{
    private const double HalfSpan = 0.4;
    private const double Speed = 10.0;
    /// <summary>The local estimate's speed: every strip of the fixture wing is inside the Reynolds range of the section data here, and not at <see cref="Speed"/>.</summary>
    private const double LocalSpeed = 6.0;
    private const double Rho = 1025.0;
    private const double Pv = 1700.0;
    private const double Depth = 0.5;
    private const int Stations = 41;
    private const int ChordPoints = 30;

    internal static void Run()
    {
        Check("Studio_Extractor_CpVcritYPlusAndHotspotsFromRawSurface", ExtractorFieldsAndHotspots);
        Check("Studio_Extractor_NegativeLoad_SuctionPeakOnLowerSide", ExtractorNegativeLoadSuctionPeak);
        Check("Studio_Extractor_PinsCarryTheirFoilDslStationAndStageAnEditForTheCause", ExtractorPinsStationAndEdit);
        Check("Studio_Extractor_SectionSlicesAtPresetsAndMirroredEta", ExtractorSlices);
        Check("Studio_FlowField_AnalyticVortex_StreamlineWithinQuarterSpacingAndQCoreOnTheAxis", FlowFieldAnalyticVortex);
        Check("Studio_Extractor_StreamlinesAndQCoresFromTheSampledVelocityField", ExtractorStreamlinesAndRibbons);
        Check("Studio_Extractor_NoVelocitySample_NoStreamlinesNoCoreAndSaysWhy", ExtractorNoVelocitySample);
        Check("Studio_SectionCp_CfdAndLocalAtTheSameStation", SectionCpCfdAndLocal);
        ExtractorRun8c31();
        Check("Studio_Extractor_SweptWing_NoseIsNoSeparation_SuctionSideReversalIs", ExtractorSweptNose);
        Check("Studio_Orchestrator_LocalForces_AreTheAnalysisTiers", LocalForcesMatchAnalysis);
        Check("Studio_Orchestrator_FlowAtAnotherPoint_ComparedOnlyWithTheSamePoint", FlowComparedAtItsOwnPoint);
        Check("Studio_Extractor_BundleCapRefusedAndCannotBeRaised", ExtractorCapRefusal);
        Check("Studio_Extractor_BundleRoundTripImmutableWriteAndTamperRefusal", ExtractorRoundTrip);
        Check("Studio_Extractor_UnstructuredRawResamplesToUniformGridAndPreservesRawPeakPin", ExtractorUnstructuredResampling);
        Check("Studio_Extractor_CrossTimeWingYPlusNotMixed", ExtractorCrossTimeYPlusNotMixed);
        Check("Studio_Streamer_PollsLiveFilesUnderWriterAndStopsWithinFiveSeconds", StreamerLiveAndStop);
        Check("Studio_Orchestrator_LocalPhysicsAndSizingOnlyStiffness", OrchestratorLocal);
        Check("Studio_Orchestrator_WashoutTwistChangesLocalClAndNarrativeEmitsSideBySideDiscrepancy", OrchestratorWashoutAndDiscrepancy);
        Check("Studio_Orchestrator_PlainEnglishGrillToValidSimReq", OrchestratorSimReqGrill);
        Check("Studio_Orchestrator_FoilReqGrillKeepsStiffnessAndCleanCopy", OrchestratorFoilReqGrill);
        Check("Studio_Orchestrator_CandidatesAreTypedCommandsNotEdits", OrchestratorCandidates);
        Check("Studio_Orchestrator_ByokLoopbackWithholdsInventedNumerals", OrchestratorByokWithhold);
        Check("Studio_Orchestrator_ByokLoopbackWithholdsANumberThatOnlyACountOfTargetsHolds", OrchestratorByokCountIsNoEvidence);
        Check("Studio_Orchestrator_ByokLoopbackWithholdsAFlaggedDragWithoutItsWords", OrchestratorByokFlaggedDragKeepsItsWords);
        Check("Studio_Numerals_ARankOfOurOwnTextSupportsNoNumber", RankIsNoEvidence);
        Check("Studio_Orchestrator_ByokLoopbackTakesListMarksOut_AndChecksWhatItShows", OrchestratorByokListMarks);
        Check("Studio_Numerals_ALeadingPointIsANumber_ReadOnce", NumeralWithALeadingPoint);
        Check("Studio_Orchestrator_ByokLoopbackWithholdsEveryNumberSignThatWasNotRead", OrchestratorByokEveryNumberSignIsRead);
        Check("Studio_LocalEstimate_AStripWithoutSectionDrag_GivesNoTotalAndNoLiftToDrag_AndSaysWhy", LocalDragNeedsEveryStrip);
        Check("Studio_SolvedRun_ForceVectorsFromTheWall_HaveALiftAndNoDrag", SolvedForceVectorsHaveNoDrag);
        Check("Studio_Orchestrator_ByokLoopbackPassesGroundedProse", OrchestratorByokGrounded);
        Check("Studio_Orchestrator_OfflineWithoutKeyUsesGroundedNarrative", OrchestratorOffline);
        Check("Studio_Architecture_AnalysisNeverReferencesEditExecutorOrSession", ArchitectureNoEditExecutor);
        Check("Studio_GuidedCadEdit_CarriesLiveScalarContextAndStationEtasWithZeroCoordinates", GuidedCadEditCarriesLiveContextAndStationEtas);
        Check("Studio_InitialBrief_AiFirstDecompAndCandidateSynthesis_PreservesReferencesFencesUntrustedBriefAndMaterializesCertifiedFoilDsl43",
            InitialBriefAiFirstDecompAndCandidateSynthesis);
        StudioSolvePlanTests.Register(Check);
        StudioStudyStoreTests.Register(Check);
        StudioCompareGateTests.Register(Check);
        Check("Studio_Orchestrator_ExplainSectionChoice_ByokContextualQaGroundsSectionFactsWithholdsInventedNumeralsAndEnforcesZeroCoords",
            OrchestratorExplainSectionChoice);
    }

    // ---------------------------------------------------------------- fixture

    private static double Chord(double eta) => 0.12 - 0.05 * eta;

    private static double Thickness(double xc) =>
        0.6 * (0.2969 * Math.Sqrt(xc) - 0.1260 * xc - 0.3516 * xc * xc + 0.2843 * xc * xc * xc - 0.1015 * xc * xc * xc * xc);

    private static double SuctionAmplitude(double eta) => 0.6 + 0.8 * Math.Exp(-Math.Pow((eta - 0.38) / 0.2, 2));

    internal static double FixtureCp(double eta, double xc, bool upper) => upper
        ? -SuctionAmplitude(eta) * Math.Exp(-Math.Pow((xc - 0.1) / 0.12, 2)) - 0.2 * (1 - xc)
        : 0.3 * (1 - xc) - 0.1;

    internal static bool InReversalPocket(double eta, double xc, bool upper) => upper && eta >= 0.80 && eta <= 0.90 && xc > 0.85;

    /// <summary>
    /// Where an attached wing's wall flow runs forward, as both FR-077 wing runs show it: between the attachment line on the lower
    /// side and the nose, and at the tip edge. Stronger than the pocket, so a rule that kept either would also name the wrong one.
    /// </summary>
    internal static bool InAttachedForwardFlow(double eta, double xc, bool upper) => !upper && xc < 0.02 || eta > 0.985 && xc > 0.3;

    internal static double FixtureCfX(double eta, double xc, bool upper) =>
        InAttachedForwardFlow(eta, xc, upper) ? -0.003 : InReversalPocket(eta, xc, upper) ? -0.001 : 0.004;

    private static IEnumerable<(double Eta, double Xc, bool Upper, double X, double Y, double Z)> FixturePoints()
    {
        for (int s = 0; s < Stations; s++)
        {
            double eta = s / (double)(Stations - 1);
            double chord = Chord(eta);
            for (int i = 0; i < ChordPoints; i++)
            {
                double xc = 0.5 * (1 - Math.Cos(Math.PI * (i + 0.5) / ChordPoints));
                double half = Thickness(xc) * chord;
                yield return (eta, xc, true, xc * chord, eta * HalfSpan, half);
                yield return (eta, xc, false, xc * chord, eta * HalfSpan, -half);
            }
        }
    }

    private static string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Writes a synthetic v2512-shaped postProcessing tree; returns the case directory.</summary>
    internal static string WriteFixtureCase(bool withYPlusExcursion = true)
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-studio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        double q = 0.5 * Speed * Speed;
        var points = FixturePoints().ToList();

        var p = new StringBuilder();
        p.Append("# p  POINT_DATA ").Append(points.Count).Append('\n').Append("#  x  y  z  p\n");
        var wss = new StringBuilder();
        wss.Append("# wallShearStress  POINT_DATA ").Append(points.Count).Append('\n')
           .Append("#  x  y  z  wallShearStress_x  wallShearStress_y  wallShearStress_z\n");
        var yplus = new StringBuilder();
        yplus.Append("# yPlus  POINT_DATA ").Append(points.Count).Append('\n').Append("#  x  y  z  yPlus\n");
        double yMax = 0, ySum = 0, yMin = double.MaxValue;
        foreach (var pt in points)
        {
            p.Append(F(pt.X)).Append(' ').Append(F(pt.Y)).Append(' ').Append(F(pt.Z)).Append(' ')
             .Append(F(FixtureCp(pt.Eta, pt.Xc, pt.Upper) * q)).Append('\n');
            // OpenFOAM's wallShearStress opposes the near-wall flow, so attached flow (aft, +x) has a negative x component.
            double wx = -FixtureCfX(pt.Eta, pt.Xc, pt.Upper) * q;
            wss.Append(F(pt.X)).Append(' ').Append(F(pt.Y)).Append(' ').Append(F(pt.Z)).Append(' ')
               .Append(F(wx)).Append(" 0 0\n");
            double yp = withYPlusExcursion && Math.Abs(pt.Eta - 0.6) < 1e-9 && pt.Upper && pt.Xc < 0.01 ? 3.2 : 0.6 + 0.2 * pt.Xc;
            yMax = Math.Max(yMax, yp);
            yMin = Math.Min(yMin, yp);
            ySum += yp;
            yplus.Append(F(pt.X)).Append(' ').Append(F(pt.Y)).Append(' ').Append(F(pt.Z)).Append(' ').Append(F(yp)).Append('\n');
        }

        WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "p_wing.raw"), p.ToString());
        WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "wallShearStress_wing.raw"), wss.ToString());
        WriteText(Path.Combine(dir, "postProcessing", "wingYPlus", "500", "yPlus_wing.raw"), yplus.ToString());

        var coeff = new StringBuilder("# Force coefficients\n# Time Cd Cd(f) Cd(r) Cl Cl(f) Cl(r) CmPitch\n");
        for (int it = 1; it <= 500; it++)
        {
            double decay = Math.Exp(-it / 60.0);
            double cl = 0.45 + 0.2 * decay, cd = 0.025 + 0.01 * decay;
            coeff.Append(it).Append(' ').Append(F(cd)).Append(" 0 0 ").Append(F(cl)).Append(" 0 0 -0.05\n");
        }
        WriteText(Path.Combine(dir, "postProcessing", "forceCoeffs", "0", "coefficient.dat"), coeff.ToString());

        var info = new StringBuilder("# Solver information\n# Time U_solver Ux_initial Ux_final Ux_iters p_solver p_initial p_final p_iters p_converged U_converged\n");
        for (int it = 1; it <= 500; it++)
        {
            double r = Math.Pow(10, -4.0 * it / 500.0);
            info.Append(it).Append(" smoothSolver ").Append(F(r)).Append(' ').Append(F(r * 0.01)).Append(" 3 GAMG ")
                .Append(F(r * 0.5)).Append(' ').Append(F(r * 0.005)).Append(" 5 false false\n");
        }
        WriteText(Path.Combine(dir, "postProcessing", "solverInfo", "0", "solverInfo.dat"), info.ToString());
        WriteText(Path.Combine(dir, "postProcessing", "yPlus", "0", "yPlus.dat"),
            "# y+ ()\n# Time patch min max average\n500 wing " + F(yMin) + " " + F(yMax) + " " + F(ySum / points.Count) + "\n");
        return dir;
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    internal static FlowExtractionRequest Request(string caseDir, double? depth = Depth) =>
        new(caseDir, "11111111-1111-4111-8111-111111111111", "r1", new string('a', 64), new string('b', 64), HalfSpan, Speed, 3.0, Rho, Pv,
            depth, 1.0, [new FlowProfileStation(0.0, "root-section"), new FlowProfileStation(1.0, "tip-section")], "v2512", "kOmegaSST");

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private static void Near(double expected, double actual, double tolerance, string what) =>
        Must(Math.Abs(expected - actual) <= tolerance, string.Create(CultureInfo.InvariantCulture, $"{what}: expected {expected:G9} ± {tolerance:G3}; actual {actual:G9}"));

    private static void Cleanup(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static T Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); }
        catch (T expected) { return expected; }
        throw new InvalidOperationException(what + ": expected " + typeof(T).Name);
    }

    // ---------------------------------------------------------------- extractor

    private static void ExtractorFieldsAndHotspots()
    {
        string dir = WriteFixtureCase();
        try
        {
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Equal(Stations * ChordPoints * 2, bundle.SurfaceSamples.Count, "surface sample count");
            Must(bundle.Provenance.RunId == "11111111-1111-4111-8111-111111111111" && bundle.Provenance.SurfaceHash == new string('a', 64)
                 && bundle.Provenance.TimeDirectory == "500", "provenance binds run, surface and time");

            // Cp from kinematic p, Cf,x and tau_w from the wall-shear sign, y+ by face match: checked at every sample against the
            // fixture value at that sample's own coordinates. The mapped x/c is the strip's (first to last face), within 0.2 % of the true chord.
            foreach (var s in bundle.SurfaceSamples)
            {
                double xc = s.X / Chord(s.Y / HalfSpan);
                bool upper = s.Z >= 0;
                Must(s.IsUpper == upper, "upper or lower side");
                Near(xc, s.XOverC, 0.002, "mapped x/c");
                Near(FixtureCp(s.Eta, xc, upper), s.Cp, 1e-9, "Cp at eta " + s.Eta.ToString("0.000", CultureInfo.InvariantCulture));
                Near(FixtureCfX(s.Eta, xc, upper), s.CfX, 1e-9, "Cf,x");
                Near(Rho * Math.Abs(FixtureCfX(s.Eta, xc, upper)) * 0.5 * Speed * Speed * Math.Sign(s.CfX), s.TauW, 1e-9, "tau_w");
                Must(s.YPlus is not null, "every sample carries y+");
            }

            double sigma = (101325 + Rho * 9.80665 * Depth - Pv) / (0.5 * Rho * Speed * Speed);
            double cpMin = bundle.SurfaceSamples.Min(s => s.Cp);
            Near(cpMin, bundle.MinCp!.Value, 1e-12, "bundle MinCp");
            var cav = bundle.HotspotPins.Single(pin => pin.Kind == "cavitation");
            Near(sigma - (-cpMin), cav.Value, 1e-9, "cavitation margin sigma - (-Cp)");
            Near(0.38, cav.Eta, 0.0126, "suction peak sits at the peak station");
            var cavSample = bundle.SurfaceSamples.First(s => s.Cp == cpMin);
            Must(cav.X == cavSample.X && cav.Y == cavSample.Y && cav.Z == cavSample.Z, "cavitation pin carries the exact sample coordinates");
            double vcrit = Math.Sqrt(2 * (101325 + Rho * 9.80665 * Depth - Pv) / (Rho * -cpMin)) / DisciplinePresets.KnotsToMps;
            Near(vcrit, bundle.MinVCritKnots!.Value, 1e-9, "minimum inception speed");

            var yPin = bundle.HotspotPins.Single(pin => pin.Kind == "yplus-excursion");
            Near(3.2, yPin.Value, 1e-12, "y+ excursion value");
            Near(0.6, yPin.Eta, 1e-9, "y+ excursion station");

            var shear = bundle.HotspotPins.Where(pin => pin.Kind == "shear-reversal").ToList();
            Equal(1, shear.Count, "one reversal pocket");
            Must(shear[0].Eta >= 0.80 - 1e-9 && shear[0].Eta <= 0.90 + 1e-9 && shear[0].Value < 0, "reversal pin inside the pocket with negative tau_w");
            Must(bundle.HasShearReversal, "bundle reports shear reversal");
            Near(0.45 + 0.2 * Math.Exp(-500 / 60.0), bundle.Cl!.Value, 1e-12, "Cl from the last forceCoeffs row");
            foreach (var pin in bundle.HotspotPins)
            {
                Must(StudioSlashCommandParser.Parse(pin.SuggestedCommand).IsValid, "pin command parses: " + pin.SuggestedCommand);
                Must(StudioNarrativeBuilder.IsCopyClean(pin.Title + " " + pin.Detail, out string? violation), "pin copy is clean: " + violation);
            }

            Equal("Lowest cavitation margin", cav.Title, "a positive margin is a margin");
            // The hydrofoil lens: -Cp_min above sigma on a steady solve is a screen, not a predicted onset (COPY-1199).
            var below = FlowArtifactExtractor.Extract(Request(dir) with { WaterPvPa = 101325 + Rho * 9.80665 * Depth - 1 });
            var screened = below.HotspotPins.Single(pin => pin.Kind == "cavitation");
            Must(screened.Value < 0, "the margin is negative, got " + screened.Value);
            Equal("Suction above the cavitation number (screen)", screened.Title, "a negative margin is screened, not called an onset");
            Must(below.HotspotPins.All(pin => !pin.Title.Contains("onset", StringComparison.OrdinalIgnoreCase)), "no pin calls it an onset");
            string designRows = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "DESIGN.md"));
            Must(designRows.Contains("| COPY-1199 | " + screened.Title + " — ", StringComparison.Ordinal), "COPY-1199 in DESIGN.md is the title shown");

            // No depth: no inception speed is invented; the suction peak is still pinned.
            var noDepth = FlowArtifactExtractor.Extract(Request(dir, depth: null));
            Must(noDepth.MinVCritKnots is null && noDepth.SurfaceSamples.All(s => s.VCritKnots is null), "no depth, no inception speed");
            Must(noDepth.HotspotPins.Any(pin => pin.Kind == "suction-peak") && noDepth.HotspotPins.All(pin => pin.Kind != "cavitation"), "suction peak pin without depth");
        }
        finally { Cleanup(dir); }
    }

    /// <summary>
    /// FR-105: a negatively loaded wing's suction side is the lower surface. An artefactual low Cp on the upper (pressure)
    /// side must not take the suction-peak pin. Cl above zero keeps the upper side; Cl of zero or a missing coefficient
    /// considers every sample.
    /// </summary>
    private static void ExtractorNegativeLoadSuctionPeak()
    {
        string dir = WriteFixtureCase();
        try
        {
            double q = 0.5 * Speed * Speed;
            const double artefactCp = -4.0, suctionCp = -1.5;
            var points = FixturePoints().ToList();
            var artefact = points.First(pt => pt.Upper && Math.Abs(pt.Eta - 0.4) < 1e-12);
            var suction = points.First(pt => !pt.Upper && Math.Abs(pt.Eta - 0.5) < 1e-12);
            var p = new StringBuilder();
            p.Append("# p  POINT_DATA ").Append(points.Count).Append('\n').Append("#  x  y  z  p\n");
            foreach (var pt in points)
            {
                bool isArtefact = pt.X == artefact.X && pt.Y == artefact.Y && pt.Z == artefact.Z;
                bool isSuction = pt.X == suction.X && pt.Y == suction.Y && pt.Z == suction.Z;
                double cp = isArtefact ? artefactCp : isSuction ? suctionCp : 0.2;
                p.Append(F(pt.X)).Append(' ').Append(F(pt.Y)).Append(' ').Append(F(pt.Z)).Append(' ').Append(F(cp * q)).Append('\n');
            }
            WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "p_wing.raw"), p.ToString());

            FlowHotspotPin PinAt(double? cl)
            {
                WriteLoad(dir, cl);
                var bundle = FlowArtifactExtractor.Extract(Request(dir, depth: null));
                Equal(cl, bundle.Cl, "bundle Cl");
                return bundle.HotspotPins.Single(pin => pin.Kind == "suction-peak");
            }

            var negative = PinAt(-0.35);
            Must(negative.Y == suction.Y && negative.Z == suction.Z && negative.X == suction.X,
                "negative Cl puts the suction peak on the lower side, got x " + negative.X + " z " + negative.Z);
            Must(negative.Value == suctionCp && negative.Value > artefactCp, "the pin is the lower suction, not the upper artefact");

            var positive = PinAt(0.35);
            Must(positive.X == artefact.X && positive.Y == artefact.Y && positive.Z == artefact.Z,
                "positive Cl keeps the suction peak on the upper side");

            var zero = PinAt(0.0);
            Must(zero.X == artefact.X && zero.Z == artefact.Z, "Cl of zero considers every sample, so the global minimum wins");
            var missing = PinAt(null);
            Must(missing.X == artefact.X && missing.Z == artefact.Z, "a missing Cl considers every sample");
        }
        finally { Cleanup(dir); }
    }

    private static void WriteLoad(string dir, double? cl)
    {
        string path = Path.Combine(dir, "postProcessing", "forceCoeffs", "0", "coefficient.dat");
        if (cl is null)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        WriteText(path, "# Force coefficients\n# Time Cd Cd(f) Cd(r) Cl Cl(f) Cl(r) CmPitch\n1 0.02 0 0 " + F(cl.Value) + " 0 0 -0.05\n");
    }

    /// <summary>
    /// Item 10 (US-7c): a pin names the FoilDSL station that governs it (the nearest profile assignment, by its η) and stages the
    /// geometry edit a designer would make for its cause, in the grammar the command line accepts. The fixture's suction peak sits
    /// inboard near the nose (span 0.38, 10 % chord): a thicker section. Its reversal pocket sits outboard at the trailing edge: more
    /// washout. A y+ excursion is the mesh's, so it keeps /slice.
    /// </summary>
    private static void ExtractorPinsStationAndEdit()
    {
        string dir = WriteFixtureCase();
        try
        {
            FlowProfileStation[] stations = [new(0.0, "root-section"), new(0.35, "mid-section"), new(0.7, "outer-section"), new(1.0, "tip-section")];
            foreach (double? depth in new double?[] { Depth, null })
            {
                var bundle = FlowArtifactExtractor.Extract(Request(dir, depth) with { ProfileStations = stations });
                foreach (var pin in bundle.HotspotPins)
                {
                    var nearest = stations.MinBy(s => Math.Abs(s.Eta - Math.Abs(pin.Eta)))!;
                    Must(pin.StationEta == nearest.Eta, pin.PinId + " carries its station's eta " + nearest.Eta + ", got " + pin.StationEta);
                    Must(pin.GoverningProfileId == nearest.ProfileId, pin.PinId + " names its station's profile");
                    var parsed = StudioSlashCommandParser.Parse(pin.SuggestedCommand);
                    Must(parsed.IsValid, "pin command parses: " + pin.SuggestedCommand);
                    if (pin.Kind == "yplus-excursion") Must(parsed.Command is StudioSlashCommand.Slice, "a y+ excursion is the mesh's: it keeps /slice");
                    if (pin.Kind == "yplus-excursion") Must(pin.Detail.Contains("the mesh's, not a fault in the foil", StringComparison.Ordinal), "the y+ pin says the excursion is the mesh's (Ruling 334 T4-1): " + pin.Detail);
                    else Must(parsed.Command is StudioSlashCommand.Edit, pin.PinId + " stages an /edit, got " + pin.SuggestedCommand);
                }
                var peak = bundle.HotspotPins.Single(p => p.Kind is "cavitation" or "suction-peak");
                // The fixture's peak sits beside 10 % chord; which side it falls on picks the edit (Ruling 334 T4-2).
                bool peakAft = peak.XOverC > FlowArtifactExtractor.NoseRegionXOverC;
                Must(peak.SuggestedCommand == (peakAft ? "/edit tc -0.5%" : "/edit tc +0.5%") && peak.StationEta == 0.35,
                    $"inboard peak at {peak.XOverC:0.000} chord: a {(peakAft ? "thinner" : "thicker")} section at station 0.35, got {peak.SuggestedCommand} at {peak.StationEta}");
                Must(peak.Detail.Contains(peakAft ? "comes mostly from thickness" : "rounder nose", StringComparison.Ordinal), "the peak says why the edit helps: " + peak.Detail);
                var reversal = bundle.HotspotPins.Single(p => p.Kind == "shear-reversal");
                Must(reversal.SuggestedCommand == "/edit washout -0.6deg", "outboard trailing-edge reversal: more washout, got " + reversal.SuggestedCommand);
                Must(reversal.Detail.Contains("outer wing", StringComparison.Ordinal), "the reversal says why the edit helps");

                // A bundle written before pins carried a station keeps its bytes, so its content hash still verifies on reopen.
                var older = bundle with { HotspotPins = bundle.HotspotPins.Select(p => p with { StationEta = null }).ToList() };
                string json = Encoding.UTF8.GetString(FlowArtifactExtractor.Serialize(older));
                Must(!json.Contains("StationEta", StringComparison.Ordinal) && !json.Contains("FlowFieldSource\":null", StringComparison.Ordinal),
                    "an unset station or field source is left out of the bytes");
            }
            Must(FlowArtifactExtractor.SuggestedEdit(0.3, 0.9, reversal: true).Command == FlowArtifactExtractor.ThinnerSection,
                "an inboard reversal near the trailing edge: a thinner section");
            Must(FlowArtifactExtractor.SuggestedEdit(0.3, 0.2, reversal: true).Command == FlowArtifactExtractor.ThickerSection,
                "an inboard reversal ahead of mid-chord: a thicker section");
            // The hydrofoil lens's review of T4-2: a reversal ahead of mid-chord has its own reason line, not the suction peak's.
            var forwardReversal = FlowArtifactExtractor.SuggestedEdit(0.3, 0.2, reversal: true).Reason;
            var nosePeak = FlowArtifactExtractor.SuggestedEdit(0.3, 0.05, reversal: false).Reason;
            Must(forwardReversal != nosePeak && forwardReversal.Contains("reversal", StringComparison.Ordinal),
                "a reversal ahead of mid-chord says why for a reversal, got: " + forwardReversal);
            // Each reason line is its DESIGN.md row's text exactly, and suggests rather than promises.
            string design = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "DESIGN.md"));
            foreach (var (eta, xc, reversal, id) in new[] { (0.75, 0.5, false, "COPY-1180"), (0.3, 0.9, true, "COPY-1181"), (0.3, 0.05, false, "COPY-1182"),
                         (0.3, 0.25, false, "COPY-1197"), (0.3, 0.2, true, "COPY-1198") })
            {
                string reason = FlowArtifactExtractor.SuggestedEdit(eta, xc, reversal).Reason;
                string row = design.Split('\n').Single(l => l.StartsWith("| " + id + " |", StringComparison.Ordinal));
                Must(row.StartsWith("| " + id + " | " + reason + " — ", StringComparison.Ordinal), id + " in DESIGN.md is the line shown: " + reason);
                Must(!reason.Contains("fixes", StringComparison.OrdinalIgnoreCase), id + " never says an edit fixes");
            }
            Must(FlowArtifactExtractor.SuggestedEdit(-0.75, 0.05, reversal: false).Command == FlowArtifactExtractor.MoreWashout,
                "an outboard peak on the port side: more washout");
            // Ruling 334 T4-2: an inboard suction peak behind 10 % chord is driven by thickness, so it stages a thinner section with its own reason.
            var aft = FlowArtifactExtractor.SuggestedEdit(0.3, 0.25, reversal: false);
            Must(aft.Command == FlowArtifactExtractor.ThinnerSection && aft.Reason.Contains("comes mostly from thickness", StringComparison.Ordinal),
                "an inboard suction peak behind 10 % chord: a thinner section, got " + aft.Command + " / " + aft.Reason);
            Must(aft.Reason != FlowArtifactExtractor.SuggestedEdit(0.3, 0.9, reversal: true).Reason, "the aft peak has its own reason line");
            Must(FlowArtifactExtractor.SuggestedEdit(0.3, 0.10, reversal: false).Command == FlowArtifactExtractor.ThickerSection,
                "a suction peak at 10 % chord is still the nose's: a thicker section");
            Must(FlowArtifactExtractor.SuggestedEdit(0.75, 0.25, reversal: false).Command == FlowArtifactExtractor.MoreWashout,
                "an outboard suction peak behind 10 % chord: still more washout");
        }
        finally { Cleanup(dir); }
    }

    /// <summary>
    /// A wing swept 30 degrees with samples all along the span: its nose moves aft by 5 % of a chord across one span strip. The flow runs
    /// forward ahead of the attachment line, here 8 % back on the pressure side. Read from the strip's foremost point that looked like a
    /// separation; a reversal as far forward on the suction side is one.
    /// </summary>
    private static void ExtractorSweptNose()
    {
        FlowArtifactBundle Read(bool suctionReversal)
        {
            string dir = WriteFixtureCase();
            try
            {
                const double chord = 0.1, half = HalfSpan;
                double q = 0.5 * Speed * Speed, slope = half * Math.Tan(Math.PI / 6);
                var p = new StringBuilder("# p POINT_DATA\n# x y z p\n");
                var shear = new StringBuilder("# wallShearStress POINT_DATA\n# x y z wallShearStress_x wallShearStress_y wallShearStress_z\n");
                for (int s = 0; s <= 400; s++)
                    for (int c = 0; c <= 60; c++)
                        foreach (bool upper in new[] { true, false })
                        {
                            double eta = s / 400.0, xc = 0.5 * (1 - Math.Cos(Math.PI * c / 60.0)), z = (upper ? 1 : -1) * 0.1 * chord * Math.Sqrt(xc * (1 - xc));
                            bool forward = !upper && xc < 0.08 || suctionReversal && upper && xc is > 0.03 and < 0.06 && eta is > 0.4 and < 0.6;
                            string at = F(slope * eta + xc * chord) + " " + F(eta * half) + " " + F(z) + " ";
                            p.Append(at).Append(F((upper ? -0.5 : 0.2) * q)).Append('\n');
                            shear.Append(at).Append(F((forward ? 0.002 : -0.004) * q)).Append(" 0 0\n");
                        }
                WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "p_wing.raw"), p.ToString());
                WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "wallShearStress_wing.raw"), shear.ToString());
                Directory.Delete(Path.Combine(dir, "postProcessing", "wingYPlus"), true);
                return FlowArtifactExtractor.Extract(Request(dir));
            }
            finally { Cleanup(dir); }
        }
        var attached = Read(suctionReversal: false);
        Must(!attached.HasShearReversal && attached.HotspotPins.All(p => p.Kind != "shear-reversal") && attached.SectionSlices.All(s => !s.HasShearReversal),
            "an attached swept wing has no separation");
        var separated = Read(suctionReversal: true);
        var pin = separated.HotspotPins.Single(p => p.Kind == "shear-reversal");
        Must(separated.HasShearReversal && pin.Eta is > 0.4 and < 0.6 && pin.XOverC is > 0.03 and < 0.06, $"a reversal 3 to 6 % back on the suction side is named, at span {pin.Eta:0.00}, chord {pin.XOverC:0.000}");
    }

    /// <summary>The lattice gives forces in the wing's own axes; Studio's lift and drag are across and along the stream, as the Analysis area shows them.</summary>
    private static void LocalForcesMatchAnalysis()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var water = WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg);
        var snap = session.Snapshot();
        foreach (double alpha in new[] { 3.0, 8.0 })
        {
            var run = new AnalysisService(session, new ProductWingMethod()).EvaluateAsync(OperatingPoints.Custom(Speed, alpha, 0.45), water, Tier.VlmStrip, new Scope.Wing(), default).GetAwaiter().GetResult();
            var expected = WingCoefficients.Of(run);
            var local = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(snap.Source, snap.AcceptedId, Speed, alpha, water.Rho) { DepthRefMeters = 0.45, WaterTempC = 15 });
            Near(expected.Cl!.Value, local.Cl, 1e-9, "lift coefficient at " + F(alpha));
            Near(expected.Cdi!.Value, local.InducedCd, 1e-9, "induced drag coefficient at " + F(alpha));
            Must(local.SpanEfficiency is > 0.7 and < 1.1, "span efficiency " + F(local.SpanEfficiency));
        }
    }

    private static void FlowComparedAtItsOwnPoint()
    {
        string dir = WriteFixtureCase();
        try
        {
            byte[] foil = Foil();
            var flow = FlowArtifactExtractor.Extract(Request(dir) with { SurfaceHash = FoilSource.Parse(foil).SurfaceHash!, AlphaDeg = 5, WaterPvPa = WaterTable.At(20, OperatingPoints.SaltSalinityGPerKg).Pv });
            flow = flow with { Provenance = flow.Provenance with { SpeedMps = LocalSpeed } };
            var local = Local();   // 3 degrees
            var apart = StudioOrchestrator.BuildNarrativeInput(local, flow, FoilReq(), "r1");
            Must(apart.CfdGlideLd is not null && apart.LocalGlideLd is null, "two angles are not compared");
            Must(apart.CfdVCritKnots is null && apart.LocalVCritKnots == local.VCritKnots, "a 12-knot run does not answer for a 25-knot ceiling");
            var beside = StudioOrchestrator.EvaluateAt(foil, flow.Provenance);
            Must(beside.AlphaDeg == 5 && beside.SpeedMps == LocalSpeed, "the estimate is at the flow's point");
            Equal(StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(foil, "r1", LocalSpeed, 5, Rho) { DepthRefMeters = Depth, WaterTempC = 20 }).GlideLd!.Value.ToString("0.0000", CultureInfo.InvariantCulture),
                beside.GlideLd!.Value.ToString("0.0000", CultureInfo.InvariantCulture), "in the flow's water");
            var together = StudioOrchestrator.BuildNarrativeInput(local, flow, FoilReq(), "r1", beside);
            Equal(beside.GlideLd, together.LocalGlideLd, "the same point is compared");
            Must(StudioNarrativeBuilder.BuildNarrative(together).QualitativeAndQuantitativeSummary.Contains("at 11.7 kn and 5.0 deg", StringComparison.Ordinal), "and the point is named");
            // The verdict itself stands for a point of the same speed and angle only when its water and its depth are the same too.
            Equal(beside.GlideLd, StudioOrchestrator.BuildNarrativeInput(beside, flow, FoilReq(), "r1").LocalGlideLd, "its own water and depth are compared");
            var cold = WaterTable.At(4, 0);
            foreach (var (name, other) in new[] { ("depth", flow.Provenance with { DepthRefMeters = 1.9 }), ("no depth", flow.Provenance with { DepthRefMeters = null }),
                ("water", flow.Provenance with { WaterRhoKgPerM3 = cold.Rho, WaterPvPa = cold.Pv }), ("temperature", flow.Provenance with { WaterPvPa = cold.Pv }) })
                Equal(null, StudioOrchestrator.BuildNarrativeInput(beside, flow with { Provenance = other }, FoilReq(), "r1").LocalGlideLd, "another " + name + " is not compared");
            var fast = flow with { Provenance = flow.Provenance with { SpeedMps = 25 * DisciplinePresets.KnotsToMps } };
            Equal(flow.MinVCritKnots, StudioOrchestrator.BuildNarrativeInput(local, fast, FoilReq(), "r1").CfdVCritKnots, "a run at the ceiling speed answers for it");
        }
        finally { Cleanup(dir); }
    }

    private static void ExtractorSlices()
    {
        string dir = WriteFixtureCase();
        try
        {
            var request = Request(dir);
            var bundle = FlowArtifactExtractor.Extract(request);
            foreach (double preset in new[] { 0.00, 0.38, 0.85 })
                Must(bundle.SectionSlices.Any(s => Math.Abs(s.Eta - preset) < 1e-12), "preset slice " + preset.ToString(CultureInfo.InvariantCulture));

            foreach (double eta in new[] { 0.00, 0.38, 0.85, -0.50 })
            {
                var slice = FlowArtifactExtractor.SliceAt(bundle, eta, request.ProfileStations);
                double station = Math.Round(Math.Abs(eta) * (Stations - 1)) / (Stations - 1);
                Equal(ChordPoints, slice.UpperSamples.Count, "upper samples at " + eta.ToString(CultureInfo.InvariantCulture));
                Equal(ChordPoints, slice.LowerSamples.Count, "lower samples");
                Near(eta * HalfSpan, slice.SpanMeters, 1e-12, "span position");
                double expectedMin = Enumerable.Range(0, ChordPoints)
                    .Select(i => 0.5 * (1 - Math.Cos(Math.PI * (i + 0.5) / ChordPoints)))
                    .Min(xc => FixtureCp(station, xc, upper: true));
                Near(expectedMin, slice.MinCp!.Value, 1e-9, "slice minimum Cp");
                Must(slice.UpperSamples.Zip(slice.UpperSamples.Skip(1)).All(pair => pair.First.XOverC <= pair.Second.XOverC), "upper sorted by x/c");
                Must(Math.Sign(eta) * Math.Sign(slice.UpperSamples[0].Y) >= 0, "mirrored side keeps the requested sign");
                Must(slice.HasShearReversal == (station >= 0.80 && station <= 0.90), "shear reversal only inside the pocket");
                Must(slice.ProfileId == (Math.Abs(eta) < 0.5 ? "root-section" : "tip-section") || Math.Abs(Math.Abs(eta) - 0.5) < 1e-9, "governing profile");
            }

            var mirrored = FlowArtifactExtractor.SliceAt(bundle, -0.50, request.ProfileStations);
            var direct = FlowArtifactExtractor.SliceAt(bundle, 0.50, request.ProfileStations);
            Must(mirrored.UpperSamples.Select(s => s.Cp).SequenceEqual(direct.UpperSamples.Select(s => s.Cp)), "symmetry mirror keeps Cp");
            Must(mirrored.UpperSamples.All(s => s.Y < 0 && s.Eta < 0), "mirrored samples on port side");
            Throws<ContractError>(() => FlowArtifactExtractor.SliceAt(bundle, 0.97, request.ProfileStations), "slice outside [-0.96, 0.96]");
        }
        finally { Cleanup(dir); }
    }

    // ---------------------------------------------------------------- the solved velocity field (item 13, Ruling 333 D5)

    /// <summary>A uniform stream (U, 0, W) plus a Lamb–Oseen vortex of circulation Γ and core radius rc about the line y = yc, z = zc + (W/U)·x.</summary>
    private static (double U, double V, double W) AnalyticVortex(double x, double y, double z, double u, double w, double gamma, double rc, double yc, double zc)
    {
        double dy = y - yc, dz = z - (zc + w / u * x), r2 = dy * dy + dz * dz;
        if (r2 < 1e-24) return (u, 0, w);
        // v_θ / r = Γ (1 − exp(−r²/rc²)) / (2π r²); positive Γ turns +y toward +z (ω_x > 0).
        double omega = gamma * (1 - Math.Exp(-r2 / (rc * rc))) / (2 * Math.PI * r2);
        return (u, -omega * dz, w + omega * dy);
    }

    /// <summary>The rows of one uniform box with OpenFOAM's arraySet spacing (span / (n + 1)), points inside <paramref name="solid"/> left out.</summary>
    private static List<double[]> BoxRows((double X, double Y, double Z) origin, (double X, double Y, double Z) span, (int X, int Y, int Z) n,
        Func<double, double, double, (double U, double V, double W)> velocity, Func<double, double, double, bool>? solid = null)
    {
        var rows = new List<double[]>(n.X * n.Y * n.Z);
        double hx = span.X / (n.X + 1), hy = span.Y / (n.Y + 1), hz = span.Z / (n.Z + 1);
        for (int k = 1; k <= n.Z; k++)
            for (int j = 1; j <= n.Y; j++)
                for (int i = 1; i <= n.X; i++)
                {
                    double x = origin.X + i * hx, y = origin.Y + j * hy, z = origin.Z + k * hz;
                    if (solid?.Invoke(x, y, z) == true) continue;
                    var v = velocity(x, y, z);
                    rows.Add([x, y, z, v.U, v.V, v.W]);
                }
        return rows;
    }

    /// <summary>
    /// The tracer against a field whose streamlines are known. Tolerances, stated before the first run (Ruling 333 change 3): sampled
    /// at spacing h = 5 mm, a streamline seeded 1.5 core radii off a Lamb–Oseen vortex (rc = 20 mm, about one turn over the traced
    /// 0.9 m) stays within h/4 = 1.25 mm of the exact helix at every kept point and leaves through the outlet. The Q core lies within
    /// h/2 = 2.5 mm of the vortex axis at every plane; its strength is the circulation inside Q &gt; 0 (r &lt; 1.121 rc, 0.715 Γ for
    /// Lamb–Oseen) within 10 %; its radius, where Q is half its peak (about 0.5 rc), lies between 0.35 and 0.65 rc. A box that holds
    /// only y ≥ 0 answers for y &lt; 0 by symmetry.
    /// </summary>
    private static void FlowFieldAnalyticVortex()
    {
        const double U = 10, W = 0.5, Gamma = 0.42, Rc = 0.02, Yc = 0.30, Zc = 0.02, H = 0.005;
        var rows = BoxRows((-0.005, 0.195, -0.085), (1.01, 0.21, 0.26), (201, 41, 51),
            (x, y, z) => AnalyticVortex(x, y, z, U, W, Gamma, Rc, Yc, Zc));
        var field = FlowVelocityField.FromRows([rows], "analytic");

        double r0 = 1.5 * Rc;
        var seed = new FlowPoint3D(0.05, Yc + r0, Zc + W / U * 0.05);
        var line = field.Trace("analytic", 0, seed, U, 0.95);
        Must(line.TerminationCode == "outlet", "the analytic streamline leaves through the outlet, ended " + line.TerminationCode);
        double rate = Gamma * (1 - Math.Exp(-r0 * r0 / (Rc * Rc))) / (2 * Math.PI * r0 * r0);
        Must(rate * (0.9 / U) > 2 * Math.PI * 0.9, "the traced length covers about one turn");
        double worst = 0;
        foreach (var pt in line.Points)
        {
            double t = (pt.X - seed.X) / U, angle = rate * t;
            double ey = Yc + r0 * Math.Cos(angle), ez = Zc + W / U * pt.X + r0 * Math.Sin(angle);
            worst = Math.Max(worst, Math.Sqrt((pt.Y - ey) * (pt.Y - ey) + (pt.Z - ez) * (pt.Z - ez)));
        }
        Must(worst <= H / 4, string.Create(CultureInfo.InvariantCulture, $"the traced streamline stays within h/4 = {H / 4 * 1000:0.00} mm of the exact helix; worst {worst * 1000:0.000} mm"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"MARGIN Studio_FlowField_AnalyticVortex streamline worst {worst * 1000:0.000} mm of {H / 4 * 1000:0.00} mm"));

        var mirrored = field.Trace("mirror", 0, seed with { Y = -seed.Y }, U, 0.95);
        Must(mirrored.Points.Zip(line.Points).All(p => Math.Abs(p.First.Y + p.Second.Y) < 1e-12 && Math.Abs(p.First.Z - p.Second.Z) < 1e-12),
            "a half model's port streamline is the mirror image");

        var cores = field.TipCores(new FlowPoint3D(0.10, Yc, Zc));
        Equal(2, cores.Count, "a starboard core and its port mirror");
        var core = cores.Single(c => c.RibbonId == "tip-core-starboard");
        Must(core.CenterlinePoints.Count >= 100, "the core is followed down the box, got " + core.CenterlinePoints.Count + " planes");
        double off = core.CenterlinePoints.Select(p => Math.Sqrt((p.Y - Yc) * (p.Y - Yc) + (p.Z - Zc - W / U * p.X) * (p.Z - Zc - W / U * p.X))).Aggregate(Math.Max);
        Must(off <= H / 2, string.Create(CultureInfo.InvariantCulture, $"the Q core lies within h/2 of the axis; worst {off * 1000:0.000} mm"));
        double inner = Gamma * (1 - Math.Exp(-1.121 * 1.121));
        Near(inner, core.CoreStrength, 0.10 * inner, "the core's circulation inside Q > 0");
        Must(core.RadiusMeters >= 0.35 * Rc && core.RadiusMeters <= 0.65 * Rc, "core radius at half peak Q, got " + core.RadiusMeters);
        Must(cores.Single(c => c.RibbonId == "tip-core-port").CoreStrength == -core.CoreStrength, "the port core turns the other way");
    }

    /// <summary>The fixture wing's flow sample: the free stream at 3° and a Lamb–Oseen vortex (rc 10 mm) leaving the tip's trailing edge.</summary>
    internal static void WriteFieldSample(string dir, string time = "500")
    {
        double u = Speed * Math.Cos(3 * Math.PI / 180), w = Speed * Math.Sin(3 * Math.PI / 180);
        (double, double, double) Velocity(double x, double y, double z) => AnalyticVortex(x, y, z, u, w, 0.3, 0.01, 0.97 * HalfSpan, 0.005);
        bool Solid(double x, double y, double z) => y <= HalfSpan && x >= 0 && x <= Chord(y / HalfSpan) && Math.Abs(z) <= 0.004;
        var near = BoxRows((-0.07, 0, -0.10), (1.07, 0.5, 0.24), (106, 49, 23), Velocity, Solid);
        var tip = BoxRows((0.05, 0.32, -0.03), (0.26, 0.14, 0.08), (64, 34, 19), Velocity, Solid);
        foreach (var (name, rows) in new[] { ("near", near), ("tip", tip) })
        {
            var text = new StringBuilder();
            foreach (var r in rows) text.Append(string.Join('\t', r.Select(F))).Append('\n');
            WriteText(Path.Combine(dir, "postProcessing", FlowVelocityField.SampleObject, time, name + "_U.xy"), text.ToString());
        }
    }

    /// <summary>
    /// The extractor traces the streamlines and finds the tip cores in the run's own sampled velocity: both rows of seeds leave through
    /// the outlet, the port half mirrors the starboard half, and the starboard core sits on the fixture's vortex and turns +y toward +z.
    /// </summary>
    private static void ExtractorStreamlinesAndRibbons()
    {
        string dir = WriteFixtureCase();
        try
        {
            WriteFieldSample(dir);
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Must(bundle.FlowFieldSource == "postProcessing/flowField/500: near, tip", "the bundle names the velocity sample, got " + bundle.FlowFieldSource);
            Must(bundle.FlowFieldNote is null, "nothing to explain: " + bundle.FlowFieldNote);
            Must(bundle.Streamlines.Count >= 24, "at least 24 streamlines, got " + bundle.Streamlines.Count);
            foreach (var line in bundle.Streamlines)
            {
                Must(line.Points.Count >= 10, line.StreamlineId + " has points");
                Must(line.TerminationCode == "outlet", line.StreamlineId + " leaves through the outlet, ended " + line.TerminationCode);
                Must(line.Points[^1].X > line.Points[0].X, "streamline runs downstream");
            }
            Must(bundle.Streamlines.Where(l => l.SeedEta < 0).All(port => bundle.Streamlines.Any(sb => Math.Abs(sb.SeedEta + port.SeedEta) < 1e-12
                && sb.Points.Count == port.Points.Count && sb.Points.Zip(port.Points).All(p => Math.Abs(p.First.Y + p.Second.Y) < 1e-12))), "port lines mirror starboard lines");
            Must(bundle.Streamlines.Any(l => l.SeedEta < 0) && bundle.Streamlines.Any(l => l.SeedEta > 0), "seeds on both sides");

            Equal(2, bundle.VortexRibbons.Count, "two tip-vortex cores");
            var starboard = bundle.VortexRibbons.Single(r => r.RibbonId == "tip-core-starboard");
            var port = bundle.VortexRibbons.Single(r => r.RibbonId == "tip-core-port");
            Must(starboard.CoreStrength > 0 && port.CoreStrength == -starboard.CoreStrength, "counter-rotating, equal circulation inside the core (Q > 0)");
            Must(starboard.CenterlinePoints.Count >= 10, "core trajectory");
            Must(starboard.CenterlinePoints.All(pt => Math.Abs(pt.Y - 0.97 * HalfSpan) <= 0.004 && Math.Abs(pt.Z - 0.005 - Math.Tan(3 * Math.PI / 180) * pt.X) <= 0.004),
                "the core follows the sampled vortex");
        }
        finally { Cleanup(dir); }
    }

    /// <summary>
    /// Item 13 on the kept 30-knot wing run 8c31ebd5 (example wing, 3°, salt water at 15 °C; docs/proof/fr077-speed-range): its
    /// reconstructed time 936 sampled by the pipeline's sampling step (FlowFieldSampling), the case's own postProcessing beside it. Set
    /// CFDW_FLOW_CASE_8C31 to that folder (it is outside git, 59 MB). The streamlines come from the OpenFOAM U field and are pushed
    /// down behind the wing (downwash), the starboard Q core starts at the tip and turns +y toward +z, and the bundle stays under 35 MB.
    /// </summary>
    private static void ExtractorRun8c31()
    {
        string? dir = Environment.GetEnvironmentVariable("CFDW_FLOW_CASE_8C31");
        if (string.IsNullOrWhiteSpace(dir))
        {
            Console.WriteLine("SKIP Studio_Extractor_Run8c31ebd5_StreamlinesAndQCoreFromTheOpenFoamField needs the run's sampled case (set CFDW_FLOW_CASE_8C31)");
            return;
        }
        Check("Studio_Extractor_Run8c31ebd5_StreamlinesAndQCoreFromTheOpenFoamField", () =>
        {
            const double halfSpan = 0.45, speed = 15.433332999999999, alpha = 3.0;
            var request = new FlowExtractionRequest(dir, "8c31ebd5", "r1", new string('a', 64), new string('b', 64), halfSpan, speed, alpha, 1026.021, 1705.0,
                null, 2.0, [new FlowProfileStation(0.0, "root-section"), new FlowProfileStation(1.0, "tip-section")], "v2512", "Spalart-Allmaras");
            var clock = Stopwatch.StartNew();
            var bundle = FlowArtifactExtractor.Extract(request);
            double seconds = clock.Elapsed.TotalSeconds;
            Must(bundle.FlowFieldSource == "postProcessing/flowField/936: near, tip", "traced through the run's U sample, got " + bundle.FlowFieldSource);
            Must(bundle.Streamlines.Count >= 24, "24 streamlines, got " + bundle.Streamlines.Count);
            int outlet = bundle.Streamlines.Count(l => l.TerminationCode == "outlet");
            Must(outlet >= 20, "most streamlines leave through the outlet, got " + outlet + ": "
                 + string.Join(", ", bundle.Streamlines.GroupBy(l => l.TerminationCode).Select(g => g.Key + " " + g.Count())));
            double tan = Math.Tan(alpha * Math.PI / 180);
            var inboard = bundle.Streamlines.Where(l => Math.Abs(l.SeedEta) < 0.5 && l.TerminationCode == "outlet").ToList();
            Must(inboard.Count > 0 && inboard.All(l => l.Points[^1].Z - l.Points[0].Z < tan * (l.Points[^1].X - l.Points[0].X)),
                "inboard streamlines end below the free stream's line (downwash)");
            var core = bundle.VortexRibbons.Single(r => r.RibbonId == "tip-core-starboard");
            var first = core.CenterlinePoints[0];
            Must(core.CoreStrength > 0 && first.Y > 0.85 * halfSpan && first.Y < 1.02 * halfSpan && first.X < 0.12 + 0.02,
                string.Create(CultureInfo.InvariantCulture, $"the starboard core starts at the tip trailing edge and turns +y toward +z; first point ({first.X:0.000}, {first.Y:0.000}, {first.Z:0.0000}), circulation inside the core (Q > 0) {core.CoreStrength:0.000}"));
            long bytes = FlowArtifactExtractor.Serialize(bundle).LongLength;
            Must(bytes <= FlowArtifactExtractor.MaxBundleBytes, "the bundle stays under 35 MB, " + bytes);
            var last = core.CenterlinePoints[^1];
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"MARGIN Studio_Extractor_Run8c31ebd5 bundle {bytes / 1048576.0:0.00} MB of 35; extract {seconds:0.0} s; outlet {outlet}/{bundle.Streamlines.Count}; core {core.CenterlinePoints.Count} planes from ({first.X:0.000}, {first.Y:0.0000}, {first.Z:0.0000}) to ({last.X:0.000}, {last.Y:0.0000}, {last.Z:0.0000}) m, circulation inside the core (Q > 0) {core.CoreStrength:0.0000} m2/s, radius {core.RadiusMeters * 1000:0.0} mm"));
        });
    }

    /// <summary>
    /// Item 14 (US-7): the section pressure plot at the slice shows the CFD wall pressure and the product's own section method at the
    /// same station. The local curve is the panel solve of the section at |η| (not a neighbouring station) at the effective angle the
    /// lattice gives it, the same on either side of the wing; the plot holds exactly the slice's samples and the panel values, each side
    /// its own labelled line; without a local curve it says why.
    /// </summary>
    private static void SectionCpCfdAndLocal()
    {
        string dir = WriteFixtureCase();
        try
        {
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            var request = Request(dir);
            var slice = FlowArtifactExtractor.SliceAt(bundle, 0.38, request.ProfileStations);
            byte[] foil = Foil();
            var clock = Stopwatch.StartNew();
            var solver = new StudioFlowCharts.LocalSectionSolver(foil, bundle.Provenance);
            double build = clock.Elapsed.TotalSeconds;
            clock.Restart();
            var station = solver.At(0.38);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"MARGIN Studio_SectionCp local solver {build:0.00} s once, {clock.Elapsed.TotalMilliseconds:0} ms per slice"));
            Near(0.38, station.Eta, 1e-12, "the local section is the slice's station");
            Must(station.AlphaEffDeg < bundle.Provenance.AlphaDeg, "the lattice's downwash lowers the section's angle");
            var direct = PanelMethod.Solve(PanelMethod.SampleSection(foil, 0.38, PanelMethod.GoverningPanelCount), station.AlphaEffDeg);
            double gap = direct.Upper.Count != station.Estimate.Panel.Upper.Count ? double.PositiveInfinity
                : direct.Upper.Zip(station.Estimate.Panel.Upper).Concat(direct.Lower.Zip(station.Estimate.Panel.Lower)).Select(p => Math.Abs(p.First.Cp - p.Second.Cp)).Aggregate(Math.Max);
            Must(gap <= 1e-12, "the panel solve of that section at that angle; largest Cp gap " + gap + ", counts " + direct.Upper.Count + "/" + station.Estimate.Panel.Upper.Count);
            var port = solver.At(-0.38);
            Must(port.Estimate.Panel.Upper.Select(p => p.Cp).SequenceEqual(station.Estimate.Panel.Upper.Select(p => p.Cp)), "the port slice has the same local curve");

            var model = StudioFlowCharts.SectionCp(slice, station.Estimate.Panel);
            Equal(1, model.Plots.Count, "one plot");
            var plot = model.Plots[0];
            Must(plot.InvertY && plot.XTitle == "x/c", "Cp against x/c, suction up");
            var names = plot.Series.Select(s => s.Name).ToArray();
            Must(names.SequenceEqual([StudioFlowCharts.CfdUpper, StudioFlowCharts.CfdLower, StudioFlowCharts.LocalUpper, StudioFlowCharts.LocalLower]),
                "four labelled lines: " + string.Join(", ", names));
            Must(plot.Series[0].Points.SequenceEqual(slice.UpperSamples.OrderBy(s => s.XOverC).Select(s => new ChartPoint(s.XOverC, s.Cp)))
                 && plot.Series[1].Points.SequenceEqual(slice.LowerSamples.OrderBy(s => s.XOverC).Select(s => new ChartPoint(s.XOverC, s.Cp))), "CFD lines are the slice's samples");
            Must(plot.Series[2].Points.SequenceEqual(station.Estimate.Panel.Upper.OrderBy(p => p.X).Select(p => new ChartPoint(p.X, p.Cp)))
                 && plot.Series[3].Points.SequenceEqual(station.Estimate.Panel.Lower.OrderBy(p => p.X).Select(p => new ChartPoint(p.X, p.Cp))), "local lines are the panel values");
            Must(plot.Series[2].Colour != plot.Series[0].Colour && plot.Series[1].Dashed && !plot.Series[0].Dashed, "CFD and local differ by colour, the sides by dash");
            Must(model.Title == "Pressure at span 0.38" && model.Legend.Contains("panel method", StringComparison.Ordinal)
                 && StudioNarrativeBuilder.IsCopyClean(model.Legend, out _), "title and legend: " + model.Title + " / " + model.Legend);

            var cfdOnly = StudioFlowCharts.SectionCp(slice, null, "The foil does not parse.");
            Equal(2, cfdOnly.Plots[0].Series.Count, "without a local curve only the CFD lines");
            Must(cfdOnly.Legend.EndsWith("The foil does not parse.", StringComparison.Ordinal), "and the legend says why");
        }
        finally { Cleanup(dir); }
    }

    /// <summary>
    /// Ruling 333 D5: where the run sampled no velocity, no streamline and no vortex core is drawn, and the bundle says why in plain words.
    /// </summary>
    private static void ExtractorNoVelocitySample()
    {
        string dir = WriteFixtureCase();
        try
        {
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Must(bundle.Streamlines.Count == 0 && bundle.VortexRibbons.Count == 0, "no velocity sample: no streamlines and no core, got "
                 + bundle.Streamlines.Count + " and " + bundle.VortexRibbons.Count);
            Must(bundle.FlowFieldSource is null, "no field source");
            Must(bundle.FlowFieldNote is { Length: > 0 } note && note.Contains("did not sample the water velocity", StringComparison.Ordinal)
                 && StudioNarrativeBuilder.IsCopyClean(note, out _), "the bundle says why in clean words: " + bundle.FlowFieldNote);
            var reread = FlowArtifactExtractor.ReadBundle(FlowArtifactExtractor.WriteBundle(bundle, Path.Combine(dir, "bundles")));
            Must(reread.FlowFieldNote == bundle.FlowFieldNote, "the reason survives the round trip");
        }
        finally { Cleanup(dir); }
    }

    private static void ExtractorCapRefusal()
    {
        string dir = WriteFixtureCase();
        try
        {
            Equal(35L * 1024 * 1024, FlowArtifactExtractor.MaxBundleBytes, "bundle cap");
            var small = Throws<ContractError>(() => FlowArtifactExtractor.Extract(Request(dir) with { MaxBundleBytes = 50_000 }), "cap refusal");
            Equal("STU-FLOW-BUNDLE-CAP", small.Code, "cap refusal code");
            var raised = Throws<ContractError>(() => FlowArtifactExtractor.Extract(Request(dir) with { MaxBundleBytes = FlowArtifactExtractor.MaxBundleBytes + 1 }), "cap cannot be raised");
            Equal("STU-FLOW-BUNDLE-CAP", raised.Code, "raised cap code");
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Must(bundle.EstimatedDiskBytes > 0 && bundle.EstimatedDiskBytes <= FlowArtifactExtractor.MaxBundleBytes, "bundle inside the cap");
            Equal(bundle.EstimatedDiskBytes, (long)FlowArtifactExtractor.Serialize(bundle).Length, "estimated bytes are the serialized bytes");
        }
        finally { Cleanup(dir); }
    }

    private static void ExtractorRoundTrip()
    {
        string dir = WriteFixtureCase();
        try
        {
            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Must(bundle.BundleId.StartsWith("flow-", StringComparison.Ordinal) && bundle.ContentHash.Length == 64, "content-addressed id");
            string flowDir = Path.Combine(dir, "flow");
            string path = FlowArtifactExtractor.WriteBundle(bundle, flowDir);
            Equal(Path.Combine(Path.GetFullPath(flowDir), bundle.BundleId + FlowArtifactExtractor.BundleExtension), path, "content-addressed file name");
            var read = FlowArtifactExtractor.ReadBundle(path);
            Equal(bundle.ContentHash, read.ContentHash, "hash survives the round trip");
            Equal(bundle.SurfaceSamples.Count, read.SurfaceSamples.Count, "samples survive");
            Must(FlowArtifactExtractor.Serialize(read).AsSpan().SequenceEqual(FlowArtifactExtractor.Serialize(bundle)), "byte-identical re-serialization");

            // READER-SHARE: a reader holding a bundle with delete sharing never blocks a write. A new result is a new immutable
            // file, and rewriting the held bundle is a no-op rather than a replace.
            var second = FlowArtifactExtractor.Extract(Request(dir) with { AlphaDeg = 4.0 });
            string secondPath;
            using (var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                secondPath = FlowArtifactExtractor.WriteBundle(second, flowDir);
                Equal(path, FlowArtifactExtractor.WriteBundle(bundle, flowDir), "rewriting the held bundle is a no-op");
                Equal(bundle.ContentHash, FlowArtifactExtractor.ReadBundle(path).ContentHash, "a second delete-sharing reader opens beside the holder");
                Must(holder.ReadByte() >= 0, "the holder still reads its bytes");
            }
            Must(!string.Equals(path, secondPath, StringComparison.Ordinal), "a different result is a different file");
            Equal(second.ContentHash, FlowArtifactExtractor.ReadBundle(secondPath).ContentHash, "second bundle reads back");
            Equal(2, Directory.GetFiles(flowDir).Length, "no temporary file left behind");

            string text = File.ReadAllText(secondPath);
            string tampered = text.Replace("\"AlphaDeg\":4", "\"AlphaDeg\":5", StringComparison.Ordinal);
            Must(!string.Equals(text, tampered, StringComparison.Ordinal), "tamper target present");
            File.WriteAllText(secondPath, tampered);
            Equal("STU-FLOW-BUNDLE-HASH", Throws<ContractError>(() => FlowArtifactExtractor.ReadBundle(secondPath), "tamper refusal").Code, "tamper code");
            Equal(secondPath, FlowArtifactExtractor.WriteBundle(second, flowDir), "a damaged copy is rewritten");
            Equal(second.ContentHash, FlowArtifactExtractor.ReadBundle(secondPath).ContentHash, "the rewritten copy is intact");
        }
        finally { Cleanup(dir); }
    }

    private static void ExtractorUnstructuredResampling()
    {
        // Unstructured gmsh/snappy .raw: deterministic continuous jittered y so raw Math.Round(Eta, 3) rows are singletons,
        // plus one sharp raw suction peak (-Cp = 2.40) whose exact coordinates and magnitude must survive unsmoothed in the pin.
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-studio-unstruct-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            double q = 0.5 * Speed * Speed;
            var p = new StringBuilder("# p POINT_DATA\n# x y z p\n");
            var wss = new StringBuilder("# wallShearStress POINT_DATA\n# x y z wallShearStress_x wallShearStress_y wallShearStress_z\n");
            double peakX = 0, peakY = 0, peakZ = 0;
            const double rawPeakCp = -2.40;
            int idx = 0;
            for (int s = 0; s < 35; s++)
            {
                for (int c = 0; c < 22; c++)
                {
                    // Jitter eta uniquely per sample so raw Math.Round(Eta, 3) has sparse/singleton rows.
                    double jitter = ((idx * 37 % 101) - 50) * 0.00073;
                    double eta = Math.Clamp((s + 0.5) / 35.0 + jitter, 0.002, 0.998);
                    double xc = 0.5 * (1.0 - Math.Cos(Math.PI * (c + 0.5) / 22.0));
                    double chord = Chord(eta);
                    double half = Thickness(xc) * chord;
                    double x = xc * chord;
                    double y = eta * HalfSpan;

                    foreach (bool upper in new[] { true, false })
                    {
                        double z = upper ? half : -half;
                        bool isPeak = upper && s == 14 && c == 4;
                        double cp = isPeak ? rawPeakCp : FixtureCp(eta, xc, upper);
                        if (isPeak) (peakX, peakY, peakZ) = (x, y, z);
                        double wx = -FixtureCfX(eta, xc, upper) * q;
                        p.Append(F(x)).Append(' ').Append(F(y)).Append(' ').Append(F(z)).Append(' ').Append(F(cp * q)).Append('\n');
                        wss.Append(F(x)).Append(' ').Append(F(y)).Append(' ').Append(F(z)).Append(' ').Append(F(wx)).Append(" 0 0\n");
                    }
                    idx++;
                }
            }
            WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "p_wing.raw"), p.ToString());
            WriteText(Path.Combine(dir, "postProcessing", "wingSurface", "500", "wallShearStress_wing.raw"), wss.ToString());

            var req = Request(dir);
            var bundle = FlowArtifactExtractor.Extract(req);

            // Display samples must form uniform Math.Round(Eta, 3) chord rows per sheet for w2b's quad stitcher.
            foreach (bool upper in new[] { true, false })
            {
                var rows = bundle.SurfaceSamples.Where(s => s.IsUpper == upper).GroupBy(s => Math.Round(s.Eta, 3)).ToList();
                Must(rows.Count >= 20, "regular span rows for upper=" + upper + ", got " + rows.Count);
                int width = rows[0].Count();
                Must(width >= 20 && rows.All(r => r.Count() == width), "every span row has identical chord count");
            }

            // SliceAt works across presets and port mirror with full chord curves.
            foreach (double eta in new[] { 0.00, 0.38, 0.85, -0.50 })
            {
                var slice = FlowArtifactExtractor.SliceAt(bundle, eta, req.ProfileStations);
                Must(slice.UpperSamples.Count >= 20 && slice.LowerSamples.Count >= 20,
                    "complete slice at eta=" + eta.ToString(CultureInfo.InvariantCulture));
            }

            // Exact unsmoothed raw suction peak preserved on bundle scalar and cavitation hotspot pin (ADR-0016:54).
            Near(rawPeakCp, bundle.MinCp!.Value, 1e-12, "unsmoothed raw MinCp");
            var cav = bundle.HotspotPins.Single(pin => pin.Kind == "cavitation");
            double sigma = (101325 + Rho * 9.80665 * Depth - Pv) / (0.5 * Rho * Speed * Speed);
            Near(sigma - (-rawPeakCp), cav.Value, 1e-9, "unsmoothed cavitation margin");
            Near(peakX, cav.X, 1e-12, "raw peak X");
            Near(peakY, cav.Y, 1e-12, "raw peak Y");
            Near(peakZ, cav.Z, 1e-12, "raw peak Z");
        }
        finally { Cleanup(dir); }
    }

    private static void ExtractorCrossTimeYPlusNotMixed()
    {
        string dir = WriteFixtureCase(withYPlusExcursion: true);
        try
        {
            // Move wingYPlus/500 to wingYPlus/400 so wingSurface is at 500 while wingYPlus only exists at older time 400.
            string y500 = Path.Combine(dir, "postProcessing", "wingYPlus", "500");
            string y400 = Path.Combine(dir, "postProcessing", "wingYPlus", "400");
            Directory.Move(y500, y400);

            var bundle = FlowArtifactExtractor.Extract(Request(dir));
            Equal("500", bundle.Provenance.TimeDirectory, "surface time is 500");
            Must(bundle.YPlusP95 is null, "YPlusP95 must stay null when wingYPlus/500 is absent");
            Must(bundle.SurfaceSamples.All(s => s.YPlus is null), "no sample receives stale yPlus from time 400");
            Must(bundle.HotspotPins.All(pin => pin.Kind != "yplus-excursion"), "no yPlus hotspot pin from stale time 400");
        }
        finally { Cleanup(dir); }
    }

    // ---------------------------------------------------------------- streamer

    private sealed class Collecting<T> : IProgress<T>
    {
        private readonly List<T> items = [];
        public void Report(T value) { lock (items) items.Add(value); }
        public T[] Snapshot() { lock (items) return [.. items]; }
    }

    private static void StreamerLiveAndStop()
    {
        string dir = WriteFixtureCase();
        try
        {
            // Replace the finished forceCoeffs file with one a live writer holds open, as simpleFoam does.
            string coeffDir = Path.Combine(dir, "postProcessing", "forceCoeffs", "0");
            string coeffPath = Path.Combine(coeffDir, "coefficient.dat");
            File.Delete(coeffPath);
            using var writer = new FileStream(coeffPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            void Append(string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                writer.Write(bytes);
                writer.Flush(flushToDisk: true);
            }
            Append("# Force coefficients\n# Time Cd Cd(f) Cd(r) Cl Cl(f) Cl(r) CmPitch\n");
            for (int it = 1; it <= 40; it++) Append(it + " 0.03 0 0 0.40 0 0 -0.05\n");
            Append("41 0.03 0 0 0.4");  // a partial row mid-write is ignored, never parsed as 0.4

            // A delete-sharing reader without write sharing cannot open a file another handle is writing: the streamer must share writes.
            Throws<IOException>(() => new FileStream(coeffPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete).Dispose(),
                "a Read|Delete reader is refused while the writer holds the file");

            var streamer = new StudioInSituStreamer(new StudioStreamOptions(dir)
            {
                PollInterval = TimeSpan.FromMilliseconds(100),
                WindowIterations = 20,
                SnapshotRequest = Request(dir),
            });
            var first = streamer.Poll();
            Equal(40, first.Telemetry.Iteration, "partial row ignored");
            Near(0.40, first.Telemetry.Cl!.Value, 1e-12, "live Cl");
            Must(first.Telemetry.ResidualDropOrders.TryGetValue("Ux", out double drop) && Math.Abs(drop - 4.0 * 499 / 500) < 1e-9, "Ux residual drop in orders");
            Must(first.Telemetry.YPlusMax is > 3.1, "y+ statistics");
            Must(first.Snapshot is not null && first.Snapshot.Provenance.IsInSituCheckpoint, "first poll extracts an in-situ snapshot");
            Must(StudioNarrativeBuilder.IsCopyClean(first.Summary, out string? v), "frame summary clean: " + v);

            var progress = new Collecting<StudioStreamFrame>();
            using var cts = new CancellationTokenSource();
            var run = streamer.RunAsync(progress, cts.Token);
            Append("1 0 0 0.41 0 0 -0.05\n");
            for (int it = 42; it <= 80; it++) Append(it + " 0.028 0 0 0.42 0 0 -0.05\n");
            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < TimeSpan.FromSeconds(10) && !progress.Snapshot().Any(f => f.Telemetry.Iteration == 80))
                Thread.Sleep(20);
            Must(progress.Snapshot().Any(f => f.Telemetry.Iteration == 80), "the streamer saw rows appended under the live writer");
            var later = progress.Snapshot().Last(f => f.Telemetry.Iteration == 80);
            Must(later.Snapshot is null, "an unchanged surface time is not re-extracted");
            Must(later.Telemetry.ClHalfBand is >= 0 and < 0.02, "Cl window half band over the last 20 rows");

            var stop = Stopwatch.StartNew();
            cts.Cancel();
            var result = run.GetAwaiter().GetResult();
            Must(stop.Elapsed < TimeSpan.FromSeconds(5), "clean stop within 5 s, took " + stop.Elapsed.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture) + " ms");
            Equal("stopped", result.State, "stopped state");
            Must(result.FramesReported >= 2 && result.FramesReported == progress.Snapshot().Length, "every frame reported once");
            var frames = progress.Snapshot();
            Must(frames.Zip(frames.Skip(1)).All(pair => pair.Second.Sequence == pair.First.Sequence + 1), "frames are sequenced");
        }
        finally { Cleanup(dir); }
    }

    // ---------------------------------------------------------------- orchestrator

    internal static byte[] Foil(double tipTwistDeg = 0.0)
    {
        const string knots = "knots [0, 0, 0, 0, 0.25, 0.5, 0.75, 1, 1, 1, 1]";
        string Tw(double eta) => (eta * tipTwistDeg).ToString("0.######", CultureInfo.InvariantCulture);
        string text = "foildsl \"4.3\"\n"
            + "foil \"Sizing foil\" {\n"
            + "  units mm\n"
            + "  half_span 460 mm\n"
            + "  evaluator \"cfdw-cv\" \"2\"\n"
            + "  symmetry mirror_y\n"
            + "  planform {\n"
            + "    leading cv { degree 3 " + knots + " points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "    trailing cv { degree 3 " + knots + " points [(0, 120), (0.1, 115), (0.3, 105), (0.5, 95), (0.7, 85), (0.9, 75), (1, 70)] }\n"
            + "  }\n"
            + "  dihedral cv { degree 3 " + knots + " points [(0, 0), (0.1, 0), (0.3, 0), (0.5, 0), (0.7, 0), (0.9, 0), (1, 0)] }\n"
            + "  twist cv { degree 3 " + knots + $" points [(0, {Tw(0)}), (0.1, {Tw(0.1)}), (0.3, {Tw(0.3)}), (0.5, {Tw(0.5)}), (0.7, {Tw(0.7)}), (0.9, {Tw(0.9)}), (1, {Tw(1)})] }}\n"
            + "  thickness cv { degree 3 " + knots + " points [(0, 0.112), (0.1, 0.112), (0.3, 0.112), (0.5, 0.112), (0.7, 0.112), (0.9, 0.112), (1, 0.112)] }\n"
            + "  profiles {\n"
            + "    profile \"section-a\" {\n"
            + "      upper cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, 0.025), (0.15, 0.055), (0.35, 0.065), (0.55, 0.05), (0.75, 0.03), (0.9, 0.01), (1, 0)] }\n"
            + "      lower cv { degree 5 knots [0, 0, 0, 0, 0, 0, 0.3333333333333333, 0.6666666666666666, 1, 1, 1, 1, 1, 1] points [(0, 0), (0, -0.025), (0.15, -0.055), (0.35, -0.065), (0.55, -0.05), (0.75, -0.03), (0.9, -0.01), (1, 0)] }\n"
            + "    }\n"
            + "  }\n"
            + "  sections { at root profile \"section-a\" at tip profile \"section-a\" }\n"
            + "}\n";
        return Encoding.UTF8.GetBytes(text);
    }

    internal const string FoilReq2Text = """
        foilreq "2.0" {
          brief {
            discipline: wingfoil-surf;
            skill: advanced;
          }
          rider {
            mass: 90 kg @stated;
          }
          water {
            kind: salt @defaulted;
            temp: 15 C @defaulted;
            depth_ref: 0.45 m @stated;
          }
          envelope {
            max_span: <= 950 mm hard @stated;
            target_area: ~ 830 cm2 soft(0.8) @stated;
            target_ar: ~ 10.2 soft(0.85) @stated;
            root_tc: ~ 11.2 % soft(0.7) @stated;
          }
          stiffness {
            construction: monolithic_spar @stated;
            laminate: ud-sm-carbon-135 @stated;
            fiber_bias_deg: 10 deg @stated;
            max_tip_deflection: <= 2.0 % hard @stated;
            max_tip_twist: <= 1.5 deg soft(0.8) @stated;
            load_factor: 1.0 @stated;
            scope: "sizing-only-not-structural-signoff";
          }
          objectives {
            takeoff_speed: <= 10.8 kn high @stated;
            cavitation_ceiling: >= 25 kn hard @stated;
            glide_ld: high @stated;
          }
        }
        """;

    internal static FoilReq2Document FoilReq()
    {
        var parsed = FoilReq2Parser.Parse(FoilReq2Text);
        Must(parsed.IsValid && parsed.Document is not null, parsed.ErrorMessage ?? "FoilReq 2.0 fixture parse failed");
        return parsed.Document!;
    }

    private static readonly Lazy<StudioLocalEvaluation> CachedLocal = new(() =>
        StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(Foil(), "r1", LocalSpeed, 3.0, Rho) { FoilReq = FoilReq() }));

    private static StudioLocalEvaluation Local() => CachedLocal.Value;

    private static void OrchestratorLocal()
    {
        byte[] foil = Foil();
        var parsed = FoilSource.Parse(foil);
        var local = Local();
        Equal(parsed.SourceHash, local.SourceHash, "source hash bound");
        Equal(parsed.SurfaceHash, local.SurfaceHash, "surface hash bound");
        Near(0.46, local.HalfSpanMeters, 1e-9, "half span from the loft");
        Must(local.AreaSquareMeters > 0.080 && local.AreaSquareMeters < 0.095, "area from the loft chords");
        Near(Math.Pow(2 * local.HalfSpanMeters, 2) / local.AreaSquareMeters, local.AspectRatio, 1e-12, "aspect ratio is b^2 / S");
        Near(0.0, local.ZeroLiftAlphaDeg, 1e-6, "symmetric untwisted section has zero zero-lift angle");
        Must(local.Cl is > 0.15 and < 0.45, "VLM Cl at 3 deg is physical, got " + local.Cl.ToString("G6", CultureInfo.InvariantCulture));
        Near(0.5 * Rho * LocalSpeed * LocalSpeed * local.AreaSquareMeters * local.Cl, local.LiftNewtons, 1e-6, "lift force");
        Must(local.TotalCd is > 0.005 and < 0.10, "viscous total Cd populated");
        Must(local.GlideLd is > 5.0 and < 60.0, "viscous wing L/D populated");
        Must(local.MinCp is < 0, "local panel MinCp populated");
        Must(local.VCritKnots is > 15.0 and < 80.0, "local cavitation inception V_crit populated when depth is set");
        Must(local.TakeoffKnots is null, "an estimate at a point gives no second lowest speed (Ruling 438): the verdict takes it from WingLowestSpeed");

        // Honest unavailability when depth and rider mass are omitted.
        var bare = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(foil, "r1", LocalSpeed, 3.0, Rho));
        Must(bare.VCritKnots is null, "no depth => local V_crit stays null");
        Must(bare.TakeoffKnots is null, "no load => local takeoff stays null");

        var stiffness = local.Stiffness ?? throw new InvalidOperationException("stiffness sizing ran");
        var direct = StiffnessSizingEngine.Evaluate(foil, new StiffnessSpecInput(StiffnessConstructions.MonolithicSpar, "ud-sm-carbon-135", 10, 90 * 9.80665));
        Near(direct.OneG.TipDeflectionMeters, stiffness.OneG.TipDeflectionMeters, 1e-15, "sizing equals the engine on the same loft and load");
        Equal("rider-mass", local.StiffnessLoadBasis, "load basis is the stated rider mass");
        Equal(StiffnessScope.SizingOnly, stiffness.Scope, "sizing-only scope");
        Equal(StiffnessScope.Disclosure, local.SizingDisclosure, "sizing disclosure travels with the result");
        Must(local.CouplingDisclosure is { } coupling && coupling.Contains("inferred", StringComparison.Ordinal), "coupling disclosed as inferred");
        Must(StudioNarrativeBuilder.IsCopyClean(local.SizingDisclosure + " " + local.CouplingDisclosure + " " + string.Join(" ", local.Assumptions), out string? v),
            "disclosure copy clean: " + v);
    }

    private static void OrchestratorWashoutAndDiscrepancy()
    {
        var baseline = Local();
        var washedOut = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(Foil(tipTwistDeg: -2.0), "r2", LocalSpeed, 3.0, Rho) { FoilReq = FoilReq() });
        Must(washedOut.Cl < baseline.Cl - 0.02, "nose-down tip washout reduces local 3D VLM Cl");
        Must(washedOut.LiftNewtons < baseline.LiftNewtons, "washout reduces lift at fixed alpha");
        Must(washedOut.ZeroLiftAlphaDeg > baseline.ZeroLiftAlphaDeg + 0.3, "washout shifts effective zero-lift angle positive");

        string dir = WriteFixtureCase();
        try
        {
            var read = FlowArtifactExtractor.Extract(Request(dir) with { SurfaceHash = baseline.SurfaceHash });
            var (ceiling, ceilingLocal) = (25 * DisciplinePresets.KnotsToMps, baseline with { SpeedMps = 25 * DisciplinePresets.KnotsToMps });
            var flow = read with { Provenance = read.Provenance with { SpeedMps = ceiling } };
            var input = StudioOrchestrator.BuildNarrativeInput(baseline, flow, FoilReq(), "r1", ceilingLocal);
            Must(input.LocalGlideLd is not null && input.CfdGlideLd is not null, "both local and CFD L/D passed to narrative");
            Must(input.LocalVCritKnots is not null && input.CfdVCritKnots is not null, "both local and CFD V_crit passed to narrative");
            Must(StudioOrchestrator.BuildNarrativeInput(baseline with { TakeoffKnots = 9.5 }, flow, FoilReq(), "r1", ceilingLocal).LocalTakeoffKnots == 9.5, "the lowest speed is passed to the narrative");

            var narrative = StudioNarrativeBuilder.BuildNarrative(input);
            var cavRow = narrative.GoalEvaluations.Single(r => r.GoalName == "Cavitation screen");
            var ldRow = narrative.GoalEvaluations.Single(r => r.GoalName == "Glide efficiency (L/D)");
            Must(cavRow.LocalValueDisplay is not null && cavRow.CfdValueDisplay is not null && cavRow.DiscrepancyDisplay is not null,
                "cavitation row reports local, CFD, and explicit discrepancy side by side");
            Must(ldRow.LocalValueDisplay is not null && ldRow.CfdValueDisplay is not null && ldRow.DiscrepancyDisplay is not null,
                "glide L/D row reports local, CFD, and explicit discrepancy side by side");
            Must(narrative.QualitativeAndQuantitativeSummary.Contains("discrepancy", StringComparison.OrdinalIgnoreCase),
                "narrative summary reports side-by-side discrepancy without averaging");
        }
        finally { Cleanup(dir); }
    }

    private static void OrchestratorSimReqGrill()
    {
        var parsed = FoilSource.Parse(Foil());
        string hash = parsed.SurfaceHash!;
        var step = StudioOrchestrator.StartSimReqGrill("r1", hash);
        Must(!step.Ready && step.MissingSlot == "speed" && step.NextQuestion is not null, "first question asks for speed");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "I want to check a 25 knot wave drop");
        Equal("trim", step.MissingSlot, "then trim");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "holding my 90 kg");
        Equal("depth", step.MissingSlot, "then depth");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "the foil runs about 45 cm deep");
        Equal("water", step.MissingSlot, "then water");
        step = StudioOrchestrator.AnswerSimReq(step.Draft, "salt water at 15 C");
        Must(step.Ready && step.SimReqText is not null && step.Document is not null, "ready with a SimReq");
        foreach (var question in new[] { StudioOrchestrator.StartSimReqGrill("r1", hash).NextQuestion })
            Must(StudioNarrativeBuilder.IsCopyClean(question, out string? qv), "question copy clean: " + qv);

        var reparsed = SimReqParser.Parse(step.SimReqText);
        Must(reparsed.IsValid && reparsed.Document is not null, reparsed.ErrorMessage ?? "SimReq text parses");
        var validation = SimReqValidator.Validate(reparsed.Document!, hash);
        Must(validation.IsValid, "SimReq validates against the accepted surface");
        var point = reparsed.Document!.Scenarios.Single();
        Must(point.Speed.Value == 25 && point.Speed.Unit == "kn" && point.SpeedTag.Kind == "@stated", "stated speed");
        Must(point.TrimKind == "hold_load" && point.TrimValue.Value == 90 && point.TrimValue.Unit == "kg", "stated load");
        Must(point.DepthRef is { Value: 0.45, Unit: "m" }, "depth in metres");
        Must(reparsed.Document.Physics.WaterKind == "ittc_seawater" && reparsed.Document.Physics.WaterTemp.Value == 15, "water");
        Must(step.Defaulted.Count > 0 && step.Defaulted.All(d => d.Length > 0), "defaulted settings are listed, never silent");

        // One plain-English sentence fills every slot; an unknown depth is kept unknown.
        var oneShot = StudioOrchestrator.AnswerSimReq(StudioOrchestrator.StartSimReqGrill("r1", hash).Draft,
            "Carve at 15 kn with 4.5 degrees in fresh water at 20 C, depth unknown");
        Must(oneShot.Ready, "one sentence fills every slot");
        var carve = SimReqParser.Parse(oneShot.SimReqText).Document!.Scenarios.Single();
        Must(carve.TrimKind == "fixed_alpha" && carve.TrimValue.Value == 4.5 && carve.DepthExplicitUnknown, "fixed alpha and explicit unknown depth");

        var stale = StudioOrchestrator.StartSimReqGrill("r1", new string('c', 64));
        stale = StudioOrchestrator.AnswerSimReq(stale.Draft, "25 kn, 90 kg, 45 cm deep, salt water 15 C");
        Must(SimReqValidator.Validate(SimReqParser.Parse(stale.SimReqText).Document!, hash).HasBlockingError, "a SimReq for another surface is stale");
    }

    private static void OrchestratorFoilReqGrill()
    {
        var doc = FoilReq();
        var question = StudioOrchestrator.NextFoilReqQuestion(doc, []);
        Must(question is not null, "the brief has an open speed and depth question");
        Must(StudioNarrativeBuilder.IsCopyClean(question!.Prompt + " " + string.Join(" ", question.Options.Select(o => o.Label)), out string? v),
            "grill copy clean: " + v);
        var answered = StudioOrchestrator.ResolveFoilReqQuestion(doc, question.QuestionId, question.Options[0].OptionId);
        Must(ReferenceEquals(doc.Stiffness, answered.Stiffness) || doc.Stiffness == answered.Stiffness, "stiffness block preserved");
        Equal(FoilReq2Document.CurrentVersion, answered.Version, "still FoilReq 2.0");
        Must(doc.FindObjective("drop_speed") is null && answered.FindObjective("drop_speed") is not null, "answer applied to a new document only");
        Must(FoilReq2Parser.Parse(FoilReq2Serializer.Format(answered)).IsValid, "answered document round-trips");
    }

    private static void OrchestratorCandidates()
    {
        var local = Local();
        string dir = WriteFixtureCase();
        try
        {
            var flow = FlowArtifactExtractor.Extract(Request(dir));
            var input = StudioOrchestrator.BuildNarrativeInput(local, flow, FoilReq(), "r1");
            var narrative = StudioNarrativeBuilder.BuildNarrative(input);
            var candidates = StudioOrchestrator.ProposeCandidates(narrative);
            Must(candidates.Count >= 2, "ranked candidates");
            Must(candidates.Select(c => c.Rank).SequenceEqual(Enumerable.Range(1, candidates.Count)), "ranks are 1..n");
            Must(candidates.Any(c => c.Command is StudioSlashCommand.Edit { Target: "washout" } && c.ChangesGeometry), "shear reversal proposes a washout edit");
            foreach (var c in candidates)
            {
                Must(StudioSlashCommandParser.Parse(c.CommandText).Command == c.Command, "typed command is the parse of its text");
                Must(StudioNarrativeBuilder.IsCopyClean(c.Title + " " + c.ExpectedGain + " " + c.TradeOff, out string? v), "candidate copy clean: " + v);
            }
            Must(input.HasShearReversal && input.TipDeflectionPercentSemispan1g == local.Stiffness!.OneG.TipDeflectionPercentSemispan,
                "narrative input binds flow and sizing numbers");
        }
        finally { Cleanup(dir); }
    }

    private static (StudioNarrativeInput Input, IReadOnlyList<StudioGroundedFact> Ledger) GroundedInputs()
    {
        var local = Local() with { TakeoffKnots = 9.5 };   // a third target is met, so no other value of the text holds the count
        var input = StudioOrchestrator.BuildNarrativeInput(local, null, FoilReq(), "r1");
        return (input, StudioOrchestrator.BuildLedger(local, null, null));
    }

    private sealed record ByokRig(LoopbackServer Server, StudioOrchestrator Orchestrator) : IDisposable
    {
        public void Dispose() => Server.Dispose();
    }

    private static ByokRig StartByok(string? apiKey, params LoopbackReply[] replies)
    {
        const string model = "claude-sonnet-4-5";
        var server = LoopbackServer.Pinned(replies);
        var credentials = new AssistantServiceTests.InMemoryCredentialStore();
        if (!string.IsNullOrEmpty(apiKey))
            credentials.WriteKey(AssistantProviderKind.Anthropic, apiKey);
        var settings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = server.BaseUrl,
            ModelId = model,
            DailyRequestCap = 50,
            TimeoutSeconds = AssistantSettings.MinTimeoutSeconds
        };
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(def => def.Reserved
                ? new AssistantEvalItemResult(def.ItemId, def.Title, 0, 0, 0.0, def.Threshold, true, false)
                : new AssistantEvalItemResult(def.ItemId, def.Title, def.Cases.Count, def.Cases.Count, 1.0, def.Threshold, false, true))
            .ToArray();
        var receipt = AssistantEvalSuite.BuildReceipt(AssistantProviderKind.Anthropic, server.BaseUrl, model,
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero), items, AssistantEvalMode.Live, "receipt-studio-v3", "3.0");
        var store = new AssistantServiceTests.InMemorySettingsStore(settings with { EvalReceipts = [receipt] });
        var assistant = new AssistantService(credentials, store, new ByokLlmTransport(new LoopbackOnlyHandler(), disposeHandler: true),
            KnowledgeRetriever.LoadEmbedded(), () => new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        return new ByokRig(server, new StudioOrchestrator(new GuidedAssistantService(assistant)));
    }

    private static string QaJson(string text) =>
        "{\"kind\":\"contextual-qa\",\"text\":" + System.Text.Json.JsonSerializer.Serialize(text) + ",\"citations\":[\"kb:analysis-cavitation-screen\"]}";

    private static StudioNarrativeReply RunConsented(StudioOrchestrator orchestrator, StudioNarrativeInput input, IReadOnlyList<StudioGroundedFact> ledger)
    {
        var prepared = orchestrator.PrepareNarrativeAsync(input, ledger).GetAwaiter().GetResult();
        if (prepared.Final is { } final) return final;
        string sha = prepared.Guided!.Call!.Payload.PayloadSha256;
        return orchestrator.SendNarrativeAsync(prepared, sha, ledger).GetAwaiter().GetResult();
    }

    private static void OrchestratorByokWithhold()
    {
        var (input, ledger) = GroundedInputs();
        double lift = ledger.Single(f => f.Name == "lift").Value;
        string prose = string.Create(CultureInfo.InvariantCulture, $"This wing makes {lift:G6} N of lift and should reach 47.3 kn before cavitating.");
        using var rig = StartByok("sk-ant-loopback-test-key-0001", LoopbackReply.AnthropicText(QaJson(prose)));
        var prepared = rig.Orchestrator.PrepareNarrativeAsync(input, ledger).GetAwaiter().GetResult();
        Equal(0, rig.Server.RequestCount, "prepare sends nothing before consent");
        Must(prepared.Final is null && prepared.Guided?.Call is not null, "consent payload prepared");
        var reply = rig.Orchestrator.SendNarrativeAsync(prepared, prepared.Guided!.Call!.Payload.PayloadSha256, ledger).GetAwaiter().GetResult();
        Equal(1, rig.Server.RequestCount, "one provider request");
        Equal("withheld", reply.Mode, "invented number withheld");
        Must(reply.UngroundedNumerals.SequenceEqual(["47.3"]), "only the invented numeral is flagged: " + string.Join(",", reply.UngroundedNumerals));
        Equal(reply.Grounded.FullPlainText, reply.Text, "the grounded narrative replaces the prose");
        Must(!reply.Text.Contains("47.3", StringComparison.Ordinal), "invented number never reaches the reader");
        string sent = rig.Server.Requests.Single().Body;
        Must(!sent.Contains("sk-ant-loopback-test-key-0001", StringComparison.Ordinal), "the key is a header, never in the body");
    }

    /// <summary>V-26 (Ruling 410): a count of met targets supports no number in the reply, that of a quotation neither.</summary>
    private static void OrchestratorByokCountIsNoEvidence()
    {
        var (input, all) = GroundedInputs();
        var counts = StudioNarrativeBuilder.BuildNarrative(input).Counts;
        int[] planted = [counts.Met, counts.Total];
        // The ledger of this check holds no value that rounds to a count, so only the words around the count can support it.
        var ledger = all.Where(f => !planted.Contains((int)Math.Round(Math.Abs(f.Value), MidpointRounding.AwayFromZero))).ToArray();
        Must(ledger.Length > 5 && counts.Met > 1, $"the fixture meets more than one target ({counts}) and keeps a ledger ({ledger.Length})");
        using var rig = StartByok("sk-ant-loopback-test-key-0001",
            [.. planted.Select(n => $"About {n} strips separate near the tip.").Append($"Your wing {counts.MetWords}.").Select(t => LoopbackReply.AnthropicText(QaJson(t)))]);
        var wrong = new List<string>();
        foreach (int number in planted)
        {
            var reply = RunConsented(rig.Orchestrator, input, ledger);
            // No error code: the assistant's own validator let the reply through, and the Studio's check withheld it.
            if (reply.Mode != "withheld" || reply.ErrorCode is not null || !reply.UngroundedNumerals.SequenceEqual([number.ToString(CultureInfo.InvariantCulture)]))
                wrong.Add($"{number}: {reply.Mode} [{string.Join(",", reply.UngroundedNumerals)}] {reply.ErrorCode}");
        }
        Must(wrong.Count == 0, $"a number that only a count of targets holds is withheld ({counts}): " + string.Join("; ", wrong));
        var quoted = RunConsented(rig.Orchestrator, input, ledger);
        Must(quoted.Mode == "withheld" && quoted.UngroundedNumerals.SequenceEqual(planted.Select(n => $"{n}")), $"a quotation of the count has no exemption: {quoted.Mode} [{string.Join(",", quoted.UngroundedNumerals)}]");
        Must(StudioOrchestrator.FindUngroundedNumerals("The tip has 57 mm.", [], $"It has 5{counts.MetWords}7 mm.", counts).Count == 1, "the texts on both sides of a count do not become one new number");
    }

    /// <summary>
    /// Ruling 425: a drag above the checked range stands in the ledger, so its number has support. It is shown only in one sentence with
    /// "computed, not validated", and never beside a word that claims a check of it. The ledger names it, so the check starts there.
    /// </summary>
    private static void OrchestratorByokFlaggedDragKeepsItsWords()
    {
        var (local, drag) = StudioLocalPointTests.FlaggedVerdict();
        var input = StudioOrchestrator.BuildNarrativeInput(local, null, StudioLocalPointTests.Brief(), "r1");
        var ledger = StudioOrchestrator.BuildLedger(local, null, null);
        string newtons = drag.ToString("0.0", CultureInfo.InvariantCulture), whole = drag.ToString("0", CultureInfo.InvariantCulture);
        string[] refused =
        [
            $"The front wing has {newtons} N of drag at 20 kn.",
            $"At 20 kn its drag is only {newtons} N, which the checked data confirms.",
            $"At 20 kn its drag is {newtons} N, computed, not validated, and the checked data confirms it.",
            $"At 20 kn its drag is {newtons} N, computed, not validated. A measurement verifies this.",
            $"At 20 kn the drag is about {whole} newtons. It is computed, not validated.",
        ];
        string[] shown = ["The wing runs at 13.5 kn inside your range."];
        using var rig = StartByok("sk-ant-loopback-test-key-0001", [.. refused.Concat(shown).Select(t => LoopbackReply.AnthropicText(QaJson(t)))]);
        var wrong = new List<string>();
        foreach (string text in refused)
            if (RunConsented(rig.Orchestrator, input, ledger) is not { Mode: "withheld" } reply || reply.Text != reply.Grounded.FullPlainText) wrong.Add("shown: " + text);
        foreach (string text in shown)
            if (RunConsented(rig.Orchestrator, input, ledger) is { Mode: not "assistant" } reply) wrong.Add($"{reply.Mode} [{string.Join(",", reply.UngroundedNumerals)}] {reply.CopyViolation} {reply.ErrorCode}: {text}");
        Must(wrong.Count == 0, "a flagged drag and its words: " + string.Join("; ", wrong));
        // Each sentence is refused by this rule itself. The assistant's own lint refuses "validated" in any sentence, so today it withholds the cleared words too.
        string[] passed = [.. refused.Where(t => StudioOrchestrator.FlaggedWithoutWords(t, ledger) is null)];
        Must(passed.Length == 0, "the rule lets through: " + string.Join("; ", passed));
        Must(StudioOrchestrator.FlaggedWithoutWords($"At 20 kn its drag is {newtons} N, computed, not validated.", ledger) is null && StudioOrchestrator.FlaggedWithoutWords(input.LocalWords!.Flagged!, ledger) is null, "the cleared words stand");
        Must(StudioOrchestrator.FlaggedWithoutWords($"The drag is {drag / 9.80665:0.00} kg at 20 kn.", ledger) is not null && StudioOrchestrator.FlaggedWithoutWords($"The drag is {newtons} N.", []) is null, "in kilograms too, and nothing without a flagged fact");
    }

    /// <summary>V-26: the ranks of our own list of next actions are positions, so they support no number in the reply.</summary>
    private static void RankIsNoEvidence()
    {
        string ours = StudioNarrativeBuilder.BuildNarrative(GroundedInputs().Input with { TipDeflectionPercentSemispan1g = 2.5 }).FullPlainText;   // a soft tip gives a second action
        // The number and the title of each action, as our text writes them; the rest of the line can hold the same number as a value.
        var ranked = Regex.Matches(ours, @"(?m)^(\d{1,2})\. [^\[\r\n]*").ToArray();
        var wrong = ranked.Where(m => !StudioOrchestrator.FindUngroundedNumerals($"About {m.Groups[1].Value} strips separate near the tip.", [], m.Value).SequenceEqual([m.Groups[1].Value]))
            .Select(m => m.Value).ToArray();
        Must(ranked.Length > 1 && wrong.Length == 0, $"a rank of our own text supports no number: {wrong.Length} of {ranked.Length} do: " + string.Join("; ", wrong));
    }

    /// <summary>
    /// V-26, the AI Systems reads: a list mark is not judged, it is taken out. What is checked is what is shown, so a value that stands as a
    /// list mark is never seen, a list is shown with bullets, and every number that stays needs its support.
    /// </summary>
    private static void OrchestratorByokListMarks()
    {
        var (input, all) = GroundedInputs();
        var counts = StudioNarrativeBuilder.BuildNarrative(input).Counts;
        var ledger = all.Where(f => (int)Math.Round(Math.Abs(f.Value), MidpointRounding.AwayFromZero) is not (1 or 2 or 850) && (int)Math.Round(Math.Abs(f.Value), MidpointRounding.AwayFromZero) != counts.Total).ToArray();
        (string Said, string? Shown)[] cases =
        [
            ($"The span in metres is\n{counts.Total}. Check clearance.", "The span in metres is\n• Check clearance."),
            ("1. The span in metres is\n2. Check clearance.", "• The span in metres is\n• Check clearance."),
            ("1. Check clearance for the stated span in metres (approx.\n2) before riding.", "• Check clearance for the stated span in metres (approx.\n• before riding."),
            ("1. Check the tip\n2. Check the root", "• Check the tip\n• Check the root"),
            ("Do this:\n 1: Tip\n 2: Root\n 3: Rail\n 4: Fin\n 5: Mast", "Do this:\n • Tip\n • Root\n • Rail\n • Fin\n • Mast"),
            ("The span in metres is\n2", "The span in metres is\n•"),
            ("The wing has\n850 mm of span", null), ("The wing has\n850. That is the span", null), ("The wing has a span of\n47.3 m", null), ("The wing has\n47 m of span", null), ("The angle is\n-47. Check it", null),
        ];
        using var rig = StartByok("sk-ant-loopback-test-key-0001", [.. cases.Select(c => LoopbackReply.AnthropicText(QaJson(c.Said)))]);
        var wrong = new List<string>();
        foreach (var (said, shown) in cases)
        {
            var reply = RunConsented(rig.Orchestrator, input, ledger);
            if (shown is null ? reply.Mode != "withheld" || reply.UngroundedNumerals.Count == 0 : reply.Mode != "assistant" || reply.Text != shown)
                wrong.Add($"'{said}' gives {reply.Mode} '{(reply.Mode == "assistant" ? reply.Text : "")}' [{string.Join(",", reply.UngroundedNumerals)}] {reply.ErrorCode}".Replace("\n", "/", StringComparison.Ordinal));
        }
        Must(wrong.Count == 0, $"{wrong.Count} of {cases.Length} replies: " + string.Join("; ", wrong));
    }

    /// <summary>AI-03: ".5" is a number to both validators, and "0.5" and "3.5" are still one number each.</summary>
    private static void NumeralWithALeadingPoint()
    {
        string?[] first = [.. new[] { "The tip moves .5 mm.", "It moves -.5 mm.", "It moves 0.5 mm.", "It moves 3.5 mm.", "Load tip.5 first." }
            .Select(t => AssistantValidators.FindUnsupportedNumeral(t, "", new Dictionary<int, string>()))];
        string studio = string.Join(" ", StudioOrchestrator.FindUngroundedNumerals("It moves .5 mm, -.5 mm, 0.5 mm, 3.5 mm. Load tip.5 first.", [], ""));
        Must(first.SequenceEqual([".5", "-.5", "0.5", "3.5", ".5"]) && studio == ".5 -.5 0.5 3.5 .5",
            $"each number is read once: the assistant's validator [{string.Join(",", first.Select(f => f ?? "none"))}], the Studio's check [{studio}]");
        Must(StudioOrchestrator.FindUngroundedNumerals("It moves .5 mm.", [new("tip deflection", 0.5, "mm", "test")], "").Count == 0, "the ledger's 0.5 supports .5");
    }

    /// <summary>V-26, the last AI Systems read: a character that is a number is inside a number that was read and is supported, or inside a name of ours.</summary>
    private static void OrchestratorByokEveryNumberSignIsRead()
    {
        var (input, all) = GroundedInputs();
        var ledger = all.Where(f => (int)Math.Round(Math.Abs(f.Value), MidpointRounding.AwayFromZero) is not (4 or 5 or 7 or 8 or 9 or 850)).ToArray();
        double area = ledger.Single(f => f.Name == "area (cm2)").Value, span = ledger.Single(f => f.Name == "span (mm)").Value;
        string A = area.ToString("G6", CultureInfo.InvariantCulture), S = span.ToString("G6", CultureInfo.InvariantCulture);
        double cp = ledger.Single(f => f.Name == "local minimum Cp").Value;
        string C = cp.ToString("G6", CultureInfo.InvariantCulture);
        (string Said, bool Shown)[] cases =
        [
            // A sign is part of a number, however it is written; and two supported numbers do not make a third.
            .. "-\u2010\u2011\u2012\u2013\u2212\uFE63\uFF0D\u207B".Select(dash => ($"The offset is {dash}{S} mm.", false)), ($"The offset is - {S} mm.", false), ($"The lowest Cp is {C[1..]}.", false),
            .. ",'\u2019\u00B7^\u00A0\u2009\u202F".Select(join => ($"The span is {S}{join}{S} mm.", false)),
            ($"The lowest Cp is {C}, and the load goes with V\u00B2, not with m/s\u00B2.", true), ($"The lowest Cp is \u2212{C[1..]}.", true),
            ("Span (mm)........850", false), ("The span is \u2167 metres.", false), ("The span is \uFF18\uFF15\uFF10 mm.", false), ("The tip moves \u00BD mm.", false),
            ("The span is 850mm.", false), ("The lift is 10\u2078 N.", false), ("The span is \U0001D7E0 metres.", false), ("See item \u2467 first.", false), ("The wing is an x850 type.", false), ("The span is S-850.", false),
            ($"The span is {S[..1]}\u200B{S[1..]} mm.", false),
            ($"The wing has {A} cm\u00B2 of area.", true), ($"The wing has {A} cm2 of area.", true), ($"Span (mm)........{S}", true), ($"The span is {S}mm.", true),
            // The edge of our own names: one digit further is a number.
            ("The wing is a 9D shape.", false), ("The wing is a 4D shape.", false), ("Ncrit 7 stands for clean water.", false), ("The wing has 5 cm8 of area.", false), ($"The wing has {A} cm8 of area.", false), ("The load goes with V8.", false),
            ("A 3D run says more than the 2D panels, and the 1D beam is a sizing estimate.", true), ("Ncrit 4 stands for clean water.", true),
        ];
        using var rig = StartByok("sk-ant-loopback-test-key-0001", [.. cases.Select(c => LoopbackReply.AnthropicText(QaJson(c.Said)))]);
        var wrong = new List<string>();
        foreach (var (said, shown) in cases)
        {
            var reply = RunConsented(rig.Orchestrator, input, ledger);
            if (reply.Mode != (shown ? "assistant" : "withheld") || (shown && reply.Text != said))
                wrong.Add($"'{string.Concat(said.Select(c => c < 128 ? $"{c}" : $"<{(int)c:X4}>"))}' gives {reply.Mode} [{string.Join(",", reply.UngroundedNumerals)}] {reply.ErrorCode}");
        }
        Must(wrong.Count == 0, $"{wrong.Count} of {cases.Length} replies: " + string.Join("; ", wrong));
    }

    /// <summary>A drag total over a part of the wing reads too low: one strip without a section drag gives no total, and every text says so.</summary>
    private static void LocalDragNeedsEveryStrip()
    {
        // The Studio's own fixed point in warm water: the wide strips are above the Reynolds range of the section data.
        var local = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(Foil(), "r1", 12.86, 2.5, 1026.02) { WaterTempC = 22, DepthRefMeters = 0.45 });
        var full = StudioOrchestrator.EvaluateLocal(new StudioLocalRequest(Foil(), "r1", 6.0, 2.5, 1026.02) { WaterTempC = 22, DepthRefMeters = 0.45 });
        const string why = "Not assessed: a part of the wing has no section drag, because Re is outside the polar's range";
        Must(local.TotalCd is null && local.GlideLd is null && local.TotalDragNewtons is null, $"no total over a part of the wing: Cd {local.TotalCd}, L/D {local.GlideLd}, drag {local.TotalDragNewtons} N");
        Must(full.TotalCd is > 0 && full.GlideLd is > 0 && full.DragNotAssessed is null, $"every strip has a section drag at 6 m/s: {full.DragNotAssessed}");
        Equal(why, local.DragNotAssessed, "the estimate says why");
        var narrative = StudioNarrativeBuilder.BuildNarrative(StudioOrchestrator.BuildNarrativeInput(local, null, null, "r1"));
        var row = narrative.GoalEvaluations.Single(r => r.GoalName == "Glide efficiency (L/D)");
        Must(row.LocalValueDisplay == why + " (25.0 kn, +2.5°, 22 °C water)" && row.Status == "Pending" && narrative.FullPlainText.Contains(why, StringComparison.Ordinal), $"the goal row says so and is not met: {row}");
        var held = StudioNarrativeBuilder.BuildNarrative(StudioOrchestrator.BuildNarrativeInput(full, null, null, "r1")).GoalEvaluations.Single(r => r.GoalName == "Glide efficiency (L/D)");
        Must(held.LocalValueDisplay == string.Create(CultureInfo.InvariantCulture, $"{full.GlideLd:0.0} (11.7 kn, +2.5°, 22 °C water)"), "a value stands beside its speed, angle and water: " + held.LocalValueDisplay);
        var preview = LocalFlowBundleSynthesizer.Synthesize(Foil(), "r1", local.SurfaceHash, 25.0, 2.5, water: local.Water);
        Must(preview.Cl is not null && preview.Cd is null && preview.SpanForceVectors!.Any(f => double.IsNaN(f.DragPerMeterN)) && preview.SpanForceVectors!.All(f => f.LocalCd is not 0),
            $"the local 3D preview has no total drag either: Cd {preview.Cd}");
    }

    /// <summary>Ruling 414, item 6: the wall samples of a solved run give a section lift. A drag from them was an estimate under the badge of the run.</summary>
    private static void SolvedForceVectorsHaveNoDrag()
    {
        var local = LocalFlowBundleSynthesizer.Synthesize(Foil(), "r1", "surface", 18.0, 4.0);
        var solved = LocalFlowBundleSynthesizer.EnrichForPresets(local with { SpanForceVectors = null });
        var forces = solved.SpanForceVectors!;
        Must(forces.Count > 2 && forces.All(f => double.IsFinite(f.LiftPerMeterN) && double.IsFinite(f.LocalCl)), $"every vector has a lift ({forces.Count})");
        var drags = forces.Where(f => !double.IsNaN(f.DragPerMeterN) || !double.IsNaN(f.LocalCd) || f.DragFx != 0 || f.DragFy != 0 || f.DragFz != 0)
            .Select(f => string.Create(CultureInfo.InvariantCulture, $"span {f.Eta:0.00}: {f.DragPerMeterN:0.0} N/m, Cd {f.LocalCd:0.0000}")).ToArray();
        Must(drags.Length == 0, $"{drags.Length} of {forces.Count} vectors of a solved run have a drag that the run did not give: " + string.Join("; ", drags));
    }

    private static void OrchestratorByokGrounded()
    {
        var (input, ledger) = GroundedInputs();
        var span = ledger.Single(f => f.Name == "span");
        var ar = ledger.Single(f => f.Name == "aspect ratio");
        string prose = string.Create(CultureInfo.InvariantCulture,
            $"Your {span.Value * 1000:0} mm wing has an aspect ratio of {ar.Value:0.00}, so it glides well between swells.");
        using var rig = StartByok("sk-ant-loopback-test-key-0001",
            LoopbackReply.AnthropicText(QaJson(prose)),
            LoopbackReply.AnthropicText(QaJson("This is the best wing for you.")),
            new LoopbackReply(500, "{\"error\":{\"message\":\"boom\"}}"));

        var reply = RunConsented(rig.Orchestrator, input, ledger);
        Equal("assistant", reply.Mode, "grounded prose passes: " + reply.ErrorCode + " " + reply.CopyViolation);
        Equal(prose, reply.Text, "prose is passed through unchanged");
        Must(reply.UngroundedNumerals.Count == 0, "no ungrounded numerals");

        // A superlative is withheld the same way, whatever its numbers.
        var hyped = RunConsented(rig.Orchestrator, input, ledger);
        Must(hyped.Mode == "withheld" && hyped.CopyViolation is not null, "banned superlative withheld");

        // A provider failure falls back to the grounded narrative with the failure code.
        var failed = RunConsented(rig.Orchestrator, input, ledger);
        Must(failed.Mode == "fallback" && failed.ErrorCode is not null && failed.Text == failed.Grounded.FullPlainText, "provider failure falls back");
    }

    private static void OrchestratorOffline()
    {
        var (input, ledger) = GroundedInputs();
        using var rig = StartByok(apiKey: null, LoopbackReply.AnthropicText(QaJson("unused")));
        var offline = new StudioOrchestrator();
        var noKey = RunConsented(rig.Orchestrator, input, ledger);
        var noAssistant = RunConsented(offline, input, ledger);
        Equal(0, rig.Server.RequestCount, "no request without a key");
        Must(noKey.Mode == "offline" && noAssistant.Mode == "offline", "offline mode");
        Equal(StudioNarrativeBuilder.BuildNarrative(input).FullPlainText, noKey.Text, "offline text is the deterministic narrative");
        Must(noKey.Text.Contains(StudioNarrativeBuilder.SizingOnlyDisclosureText, StringComparison.Ordinal), "sizing-only disclosure in the offline narrative");
        Must(StudioOrchestrator.FindUngroundedNumerals(AssistantValidators.WithoutListMarks(noKey.Text), ledger, noKey.Grounded.FullPlainText).Count == 0, "the grounded narrative grounds itself");
    }

    private static void ArchitectureNoEditExecutor()
    {
        using var stream = new FileStream(typeof(StudioOrchestrator).Assembly.Location, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        var names = metadata.TypeReferences.Select(h => metadata.GetString(metadata.GetTypeReference(h).Name)).ToHashSet(StringComparer.Ordinal);
        Must(!names.Contains("StudioEditExecutor"), "Analysis references StudioEditExecutor");
        // Analysis reads the accepted revision only (ADR-0002): no session mutator beyond the edit verbs ArchitectureTests bans.
        string[] mutators = ["Open", "CommitAssistantEdit", "SetTipTangent", "SetTipRadius", "SetTipCap", "SetTipCornerRadius", "SetTipCornerShape",
            "AddStation", "RemoveStation", "MatchBlend", "FinishSection", "ResumeRecovery", "DiscardRecovery", "AcknowledgeSaved"];
        var offenders = new List<string>();
        foreach (var handle in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference) continue;
            string typeName = metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name);
            string name = metadata.GetString(member.Name);
            if (typeName == "AuthoringSession" && mutators.Contains(name, StringComparer.Ordinal)) offenders.Add(name);
        }
        Must(offenders.Count == 0, "AuthoringSession mutators referenced by Analysis: " + string.Join(",", offenders));
    }

    private static void GuidedCadEditCarriesLiveContextAndStationEtas()
    {
        const string liveCtx = "Wing: S = 800.0 cm2, span b = 800.0 mm, AR = 8.00, root chord = 128.0 mm, flat tip edge = 42.0 mm. Analysis: no current result.";
        var admitted = new HashSet<string>(StringComparer.Ordinal) { "my-custom-surf-110" };
        double[] stationEtas = [0.0, 0.45, 1.0];
        var req = GuidedAssistantService.CadEdit(
            "reshape the outer foil for tighter wave pocket turns",
            "rev-studio-01",
            admittedMySectionIds: admitted,
            sharedContextText: liveCtx,
            existingStationEtas: stationEtas);

        var service = new AssistantService(
            new AssistantServiceTests.InMemoryCredentialStore(),
            new AssistantServiceTests.InMemorySettingsStore(AssistantSettings.CreateDefault()),
            new ByokLlmTransport(),
            KnowledgeRetriever.LoadEmbedded());
        var offline = service.BuildOfflinePreview(
            new AssistantPreviewRequest(req.Validation.Area, req.Validation.ProposalKind, "sys", req.UserPrompt,
                ValidationContext: req.Validation, Features: AssistantFeatureSet.Guided),
            AssistantSettings.CreateDefault());

        string userWire = offline.Payload.UserPrompt;
        Must(userWire.Contains("kind=\"validation-context\"", StringComparison.Ordinal), "Validation context block missing from wire user prompt");
        Must(userWire.Contains("flat tip edge = 42.0 mm", StringComparison.Ordinal), "Live scalar wing context missing from CadEdit validation context");
        Must(userWire.Contains("my-custom-surf-110", StringComparison.Ordinal), "Admitted MySection ID missing from CadEdit validation context");
        Must(userWire.Contains("Existing station etas: 0, 0.45, 1", StringComparison.Ordinal), "Existing station etas missing from CadEdit validation context");

        // HOLD-2 (SEC-3 / AI-03): PrepareAsync must scrub standalone Environment.UserName, MachineName, and DRC attributions in CanonicalWirePreview!
        var creds = new AssistantServiceTests.InMemoryCredentialStore();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-redaction-probe-key");
        var store = new AssistantServiceTests.InMemorySettingsStore(AssistantSettings.CreateDefault());
        AssistantServiceTests.SeedPassingLiveReceiptAsync(store).GetAwaiter().GetResult();
        var liveReadyService = new AssistantService(creds, store, new ByokLlmTransport(new LoopbackOnlyHandler(), disposeHandler: true), KnowledgeRetriever.LoadEmbedded());
        var guided = new GuidedAssistantService(liveReadyService);

        string osUser = Environment.UserName;
        const string drcAttr = "DrcReviewerJaneDoe";
        string piiPrompt = $"reshape tip for {osUser} cleared by {drcAttr}";
        var piiReq = GuidedAssistantService.CadEdit(piiPrompt, "rev-studio-01", admitted, liveCtx, stationEtas);
        var prepared = guided.PrepareAsync(piiReq, RedactionContext.Empty with { DrcAttributions = [drcAttr] }).GetAwaiter().GetResult();
        Must(prepared.Call is not null, $"Expected PrepareAsync allowed, got {prepared.Blocked?.Code}: {prepared.Blocked?.Message}");
        string canonicalWire = prepared.Call!.Payload.CanonicalWirePreview;
        if (osUser.Trim().Length >= 2)
            Must(!canonicalWire.Contains(osUser, StringComparison.OrdinalIgnoreCase) && canonicalWire.Contains("[REDACTED_USER]", StringComparison.Ordinal),
                "Standalone OS username was not redacted to [REDACTED_USER] in CanonicalWirePreview");
        Must(!canonicalWire.Contains(drcAttr, StringComparison.Ordinal) && canonicalWire.Contains("[REDACTED_ATTRIBUTION]", StringComparison.Ordinal),
            "DRC attribution was not redacted to [REDACTED_ATTRIBUTION] in CanonicalWirePreview");
    }

    private static void InitialBriefAiFirstDecompAndCandidateSynthesis()
    {
        const string userBrief = """
            create a new foil for wingfoiling in free-ride (bump and jump) and wave-riding
            - 90KG rider, 8kts to 20+ kts, cavitation ~30kts
            - Limit span to under 950mm, AR > 8, Area 600-800 cm2
            - Some candidate foils for inspiration: F4 foils Orca and Piranha, F-One foils Sk8, KT Halo and Solus
            """;

        // 1. HOLD-2: NotebookOrchestrator requests MUST stamp AssistantFeatureSet.Guided so a V2-only receipt is blocked
        //    at BOTH PrepareDecompPreviewAsync AND ExecuteConsentedAsync (never slipping through on legacy Proposals).
        var decompReq = CfdWorkbench.Analysis.Notebook.NotebookOrchestrator.BuildDecompRequest(userBrief, existingSession: null);
        Must(decompReq.Features == AssistantFeatureSet.Guided,
            $"Expected BuildDecompRequest.Features == AssistantFeatureSet.Guided, got {decompReq.Features}");

        using var loopServer = LoopbackServer.Start(async ctx =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync();

            if (body.Contains("requirement-decomp", StringComparison.Ordinal))
            {
                const string decompReply = """
                    {
                      "kind": "requirement-decomp",
                      "foilReq": "foilreq \"1.0\" {\n  brief { discipline: wingfoil-freeride; skill: advanced; }\n  rider { mass: 90 kg @stated; }\n  water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @defaulted; }\n  envelope {\n    max_span: <= 950 mm hard @stated;\n    target_ar: >= 8.0 soft(0.8) @stated;\n    target_area: ~ 760 cm2 soft(0.8) @stated;\n  }\n  reference \"F4 Orca\" { traits: [high-aspect-glide, pitch-stability]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"F-One Sk8\" { traits: [responsive-carve, ventilation-recovery]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  reference \"KT Halo\" { traits: [tight-turns, rail-to-rail]; policy: \"conceptual-only-no-proprietary-geometry\"; confidence: Flagged; }\n  objectives {\n    takeoff_speed: <= 10.5 kn high @stated;\n    top_speed: >= 22.0 kn medium @stated;\n    cavitation_ceiling: >= 30.0 kn high @stated;\n  }\n}\n",
                      "summary": "90 kg wingfoil freeride and wave brief with <= 950 mm hard span cap and conceptual inspiration traits.",
                      "provenance": [
                        { "fieldName": "rider.mass", "tag": "Stated", "valueDisplay": "90 kg", "reason": "User brief" },
                        { "fieldName": "envelope.max_span", "tag": "Stated", "valueDisplay": "<= 950 mm", "reason": "User brief" },
                        { "fieldName": "references", "tag": "Stated", "valueDisplay": "F4 Orca, F-One Sk8, KT Halo", "reason": "Conceptual inspiration only" }
                      ]
                    }
                    """;
                await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(decompReply, 220, 180).Body);
                return;
            }

            const string deltaReply = """
                {
                  "kind": "candidate-intent-delta",
                  "spanMeters": 0.910,
                  "areaSquareMeters": 0.0810,
                  "taper": 0.36,
                  "rootThicknessRatio": 0.118,
                  "anhedralDeg": -4.0,
                  "washoutDeg": -1.4,
                  "sweepQuarterChordDeg": 4.5,
                  "tipLeRadiusMm": 8.0,
                  "tipTeRadiusMm": 5.0,
                  "rootProfileId": "cfdw-surf-118",
                  "tipProfileId": "cfdw-surf-105",
                  "provenance": [
                    { "fieldName": "spanMeters", "tag": "Inferred", "valueDisplay": "910 mm", "reason": "Under 950 mm hard span cap" },
                    { "fieldName": "rootProfileId", "tag": "Inferred", "valueDisplay": "cfdw-surf-118", "reason": "Admitted GEN wave/freeride section" }
                  ]
                }
                """;
            await LoopbackServer.WriteJsonAsync(ctx.Response, 200, LoopbackReply.AnthropicText(deltaReply, 240, 150).Body);
        });

        var baseSettings = AssistantSettings.CreateDefault() with
        {
            ProviderKind = AssistantProviderKind.Anthropic,
            EndpointUrl = loopServer.BaseUrl,
            ModelId = "claude-studio-ai-first",
            TimeoutSeconds = 15
        };

        var creds = new AssistantServiceTests.InMemoryCredentialStore();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-studio-phase4-analysis-test");
        var store = new AssistantServiceTests.InMemorySettingsStore(baseSettings);

        // Seed a V2-only receipt first and verify NotebookOrchestrator refuses PrepareDecompPreviewAsync cleanly (AI-06 / HOLD-2)!
        var v2Items = AssistantEvalSuite.GetSuiteDefinition()
            .Where(d => AssistantEvalSuite.V2ItemIds.Contains(d.ItemId))
            .Select(d => d.Reserved
                ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
                : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true))
            .ToArray();
        var v2Receipt = AssistantEvalSuite.BuildReceipt(
            baseSettings.ProviderKind, baseSettings.EndpointUrl, baseSettings.ModelId,
            DateTimeOffset.UtcNow, v2Items, AssistantEvalMode.Live, "v2-only-studio", AssistantEvalThresholds.V2);
        store.SaveSettingsAsync(baseSettings with { EvalReceipts = [v2Receipt] }).GetAwaiter().GetResult();

        using var transport = new ByokLlmTransport();
        var service = new AssistantService(creds, store, transport, KnowledgeRetriever.LoadEmbedded());
        var orchestrator = new CfdWorkbench.Analysis.Notebook.NotebookOrchestrator(service);

        var blockedByV2 = orchestrator.PrepareDecompPreviewAsync(userBrief).GetAwaiter().GetResult();
        Must(!blockedByV2.Allowed && blockedByV2.BlockKind == AssistantGateBlockKind.UnevaluatedModel,
            $"V2-only receipt MUST block NotebookOrchestrator.PrepareDecompPreviewAsync under AssistantFeatureSet.Guided, got Allowed={blockedByV2.Allowed}");

        // Now mint V3 passing receipt and verify Consent A -> Consent B fences untrusted brief, preserves conceptual references, and materializes Certified FoilDSL 4.3!
        AssistantServiceTests.SeedPassingLiveReceiptAsync(store).GetAwaiter().GetResult();

        var prepA = orchestrator.PrepareDecompPreviewAsync(userBrief).GetAwaiter().GetResult();
        Must(prepA.Allowed && prepA.Prepared is not null, $"Expected Consent A allowed on V3 receipt, got {prepA.BlockCode}: {prepA.Message}");
        Must(prepA.Prepared!.Payload.UserPrompt.Contains("<<<CFDW_QUOTED_DATA", StringComparison.Ordinal) &&
             prepA.Prepared.Payload.UserPrompt.Contains("F4 foils Orca", StringComparison.Ordinal),
            "Untrusted user brief and inspiration references must be fenced inside <<<CFDW_QUOTED_DATA");

        var decompOut = orchestrator.ExecuteDecompAsync(
            prepA.Prepared,
            prepA.Prepared.Payload.PayloadSha256,
            rawUserPromptForTurn: userBrief).GetAwaiter().GetResult();
        Must(decompOut.Succeeded && decompOut.Document is not null && decompOut.RequirementVersion is not null,
            $"ExecuteDecompAsync failed: {decompOut.ErrorCode} {decompOut.ErrorMessage}");
        Equal(3, decompOut.Document!.References.Count, "All 3 conceptual inspiration references preserved in FoilReq");
        Must(decompOut.Document.References.All(r => r.Policy == CfdWorkbench.Core.Notebook.FoilReqDocument.ConceptualReferencePolicy),
            "All references must enforce policy: conceptual-only-no-proprietary-geometry");

        var prepB = orchestrator.PrepareCandidateDeltaPreviewAsync(decompOut.Document, userBrief).GetAwaiter().GetResult();
        Must(prepB.Allowed && prepB.Prepared is not null && prepB.Prepared.Features == AssistantFeatureSet.Guided,
            "Expected Consent B allowed with Features == AssistantFeatureSet.Guided");
        Must(prepB.Prepared!.Payload.PayloadSha256 != prepA.Prepared.Payload.PayloadSha256,
            "Consent A and Consent B must carry distinct byte-exact SHA-256 payload hashes (AI-04)");

        var candOut = orchestrator.ExecuteCandidateSynthesisAsync(
            prepB.Prepared,
            prepB.Prepared.Payload.PayloadSha256,
            decompOut.Document,
            decompOut.RequirementVersion!.ReqVersionId).GetAwaiter().GetResult();
        Must(candOut.Succeeded && candOut.Candidate is { GeometryStatus: "Certified" },
            $"Expected Certified candidate synthesis, got {candOut.ErrorCode}: {candOut.ErrorMessage}");

        byte[] dslBytes = CfdWorkbench.Core.Notebook.NotebookRecords.MaterializeCandidateDsl(candOut.Candidate!.Delta, "Studio AI Candidate");
        string dslText = Encoding.UTF8.GetString(dslBytes);
        Must(dslText.Contains("foildsl \"4.3\"", StringComparison.Ordinal) && dslText.Contains("corners {", StringComparison.Ordinal),
            "Synthesized candidate must materialize FoilDSL 4.3 rounded-tip geometry without raw coordinates");
    }

    private static void OrchestratorExplainSectionChoice()
    {
        var foilBytes = Foil();
        var req = FoilReq();
        var localEval = Local();

        var report = StudioExplainBuilder.BuildFromBytes(foilBytes, "the foil section choice", req, "r1");
        Must(report.Focus == StudioExplainFocus.Section && report.Stations.Count >= 2,
            $"Expected Section focus with >=2 stations, got {report.Focus} ({report.Stations.Count} stations)");

        var ledger = StudioOrchestrator.BuildExplainLedger(report, localEval);
        var rootTc = ledger.First(f => f.Name == "root thickness ratio (%)");
        string groundedProse = string.Create(
            CultureInfo.InvariantCulture,
            $"Section {report.Stations[0].Designation} ({report.Stations[0].ProfileId}) uses {rootTc.Value:0.0} % root thickness to balance low-end wave lift against cavitation suction peaks.");
        string inventedNumeralProse = string.Create(
            CultureInfo.InvariantCulture,
            $"Section {report.Stations[0].Designation} has {rootTc.Value:0.0} % thickness and cavitates at 53.9 kn.");

        using var rig = StartByok("sk-ant-explain-loopback-001",
            LoopbackReply.AnthropicText(QaJson(groundedProse)),
            LoopbackReply.AnthropicText(QaJson(inventedNumeralProse)));

        var prep1 = rig.Orchestrator.PrepareExplainAsync(report, ledger).GetAwaiter().GetResult();
        Equal(0, rig.Server.RequestCount, "PrepareExplainAsync sends 0 pre-consent HTTP requests (AI-04)");
        Must(prep1.Final is null && prep1.Guided?.Call is not null, "Expected prepared ContextualQa call");
        string previewWire = prep1.Guided!.Call!.Payload.UserPrompt;
        Must(previewWire.Contains(report.Stations[0].ProfileId, StringComparison.Ordinal) &&
             previewWire.Contains("the foil section choice", StringComparison.Ordinal),
            "Prepared wire payload must include active section profile ID and user topic");
        // COMMIT-04: verify zero raw coordinate pairs (e.g. '1.000000 0.000000') in wire prompt.
        Must(!System.Text.RegularExpressions.Regex.IsMatch(previewWire, @"\b0\.\d{5,}\s+[-+]?0\.\d{5,}\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant),
            "COMMIT-04: /explain wire payload must never transmit raw airfoil coordinate tables");

        var reply1 = rig.Orchestrator.SendExplainAsync(prep1, prep1.Guided.Call.Payload.PayloadSha256).GetAwaiter().GetResult();
        Equal(1, rig.Server.RequestCount, "SendExplainAsync transmits exactly 1 consented HTTP request");
        Equal("assistant", reply1.Mode, $"Expected grounded section explanation to pass, got {reply1.Mode} ({reply1.ErrorCode} {reply1.CopyViolation})");
        Equal(groundedProse, reply1.Text);

        var prep2 = rig.Orchestrator.PrepareExplainAsync(report, ledger).GetAwaiter().GetResult();
        var reply2 = rig.Orchestrator.SendExplainAsync(prep2, prep2.Guided!.Call!.Payload.PayloadSha256).GetAwaiter().GetResult();
        Equal("withheld", reply2.Mode, "Invented numeral 53.9 in /explain reply must be withheld (AI-03)");
        Must(reply2.UngroundedNumerals.Contains("53.9") && !reply2.Text.Contains("53.9", StringComparison.Ordinal),
            "Withheld /explain reply must fall back to deterministic report without leaking 53.9");

        var offlineOrch = new StudioOrchestrator();
        var offlinePrep = offlineOrch.PrepareExplainAsync(report, ledger).GetAwaiter().GetResult();
        Must(offlinePrep.Final is { Mode: "offline" } && offlinePrep.Final.Text == report.ExplanationText,
            "Offline orchestrator must return deterministic section rationale with 0 network calls");
    }
}
