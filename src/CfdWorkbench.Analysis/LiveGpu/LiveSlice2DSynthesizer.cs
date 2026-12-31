using System.Globalization;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.LiveGpu;

/// <summary>
/// Synthesizes a high-resolution 2D spanwise <c>(X, Z)</c> fluid field, tracer comet trails, wall pressure curtain,
/// and sectional hydrodynamic force breakdown (<c>Lift</c>, <c>Drag</c>, <c>Resultant</c>, and <c>Yaw Crossflow</c>)
/// at any normalized span <c>η ∈ [-0.96, +0.96]</c>, coupling live 3D GPU D3Q19 LBM probe tensors with exact
/// placed <c>FoilDSL</c> 2D section geometry.
/// </summary>
public static class LiveSlice2DSynthesizer
{
    /// <summary>The badge of a slice through a solved run.</summary>
    public const string SolvedBadge = "3D OpenFOAM RANS section slice";
    public const int DefaultGridNx = 44;
    public const int DefaultGridNz = 28;
    private const double StandardAtmospherePa = 101_325.0;
    private const double Gravity = 9.80665;
    private const double KnotsToMps = 0.5144444444444445;

    public static Slice2DVisualizationMode ModeFromPreset(FlowVisualizationPreset preset) => preset switch
    {
        FlowVisualizationPreset.SurfacePressureAndSeparation => Slice2DVisualizationMode.PressureAndSeparation,
        FlowVisualizationPreset.StreamlinesAndSpanwiseSlices => Slice2DVisualizationMode.StreamlinesAndComets,
        FlowVisualizationPreset.WingtipVortices => Slice2DVisualizationMode.VorticityAndWakeShear,
        FlowVisualizationPreset.Cavitation => Slice2DVisualizationMode.CavitationMargin,
        _ => Slice2DVisualizationMode.VelocityAndForces
    };

    public static FlowVisualizationPreset PresetFromMode(Slice2DVisualizationMode mode) => mode switch
    {
        Slice2DVisualizationMode.PressureAndSeparation => FlowVisualizationPreset.SurfacePressureAndSeparation,
        Slice2DVisualizationMode.StreamlinesAndComets => FlowVisualizationPreset.StreamlinesAndSpanwiseSlices,
        Slice2DVisualizationMode.VorticityAndWakeShear => FlowVisualizationPreset.WingtipVortices,
        Slice2DVisualizationMode.CavitationMargin => FlowVisualizationPreset.Cavitation,
        _ => FlowVisualizationPreset.VelocityVectorsAndForces
    };

    /// <summary>
    /// The slice of <paramref name="bundle"/> at <paramref name="eta"/> on the section of <paramref name="foilDslBytes"/>. Its Cp, wall
    /// shear, critical speed and forces are those of the bundle's station at that span (<see cref="FlowArtifactExtractor.SliceAt"/>), and
    /// speed, angle and water are the bundle's own: nothing is solved here and nothing is mixed (Ruling 409 D5 a, k). Null: the bundle has
    /// no station near that span. <paramref name="stationAlphaDeg"/> gives the effective angle of a station; without it the angle is NaN,
    /// not recorded. The velocity field around the section is a picture.
    /// </summary>
    public static LiveSlice2DFluidSnapshot? Build(
        byte[] foilDslBytes,
        double eta,
        FlowArtifactBundle bundle,
        double pitchDeg = 0.0,
        double yawDeg = 0.0,
        IReadOnlyList<LiveParticleTrail3D>? trails3D = null,
        Func<double, double, double, (double Ux, double Uy, double Uz, double Cp, double VortNorm, bool Valid)>? gpuFieldSampler = null,
        Func<double, double>? stationAlphaDeg = null,
        string? profileIdHint = null,
        double phase = 0.0,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(foilDslBytes);
        ArgumentNullException.ThrowIfNull(bundle);

        double clampedEta = Math.Clamp(double.IsFinite(eta) ? eta : 0.28, -0.96, 0.96);
        double absEta = Math.Abs(clampedEta);
        FlowSectionSlice station;
        try { station = FlowArtifactExtractor.SliceAt(bundle, clampedEta, [new FlowProfileStation(clampedEta, "station")]); }
        catch (ContractError) { return null; }
        if (station.UpperSamples.Count < 4 || station.LowerSamples.Count < 4 || station.MinCp is not { } minCp) return null;
        double stationEta = station.UpperSamples[0].Eta;
        if (Math.Abs(stationEta - clampedEta) > 0.16) return null;
        // NaN: the bundle has no force near this span, so the slice shows none.
        var force = LocalFlowBundleSynthesizer.EnrichForPresets(bundle).SpanForceVectors?.Where(f => Math.Abs(f.Eta - stationEta) <= 0.14).MinBy(f => Math.Abs(f.Eta - stationEta));
        double etaSign = clampedEta < -1e-6 ? -1.0 : 1.0;

        var (_, rawHalfSpanM) = Placement.TipOf(foilDslBytes);
        double halfSpanM = Math.Max(0.05, rawHalfSpanM);
        double sliceYM = clampedEta * halfSpanM;

        double etaLo = Math.Max(0.0, absEta - 0.03);
        double etaHi = Math.Min(0.98, absEta + 0.03);
        var chordXs = Placement.ChordGrid(49);
        var placed = Placement.PlacedSections(foilDslBytes, [etaLo, absEta, etaHi], chordXs, cancellation);
        var secLo = placed[0];
        var sec = placed[1];
        var secHi = placed[2];

        double leX = sec.Upper[0].X;
        double leZ = 0.5 * (sec.Upper[0].Z + sec.Lower[0].Z);
        double teX = 0.5 * (sec.Upper[^1].X + sec.Lower[^1].X);
        double teZ = 0.5 * (sec.Upper[^1].Z + sec.Lower[^1].Z);
        double chordM = Math.Max(0.012, Math.Sqrt((teX - leX) * (teX - leX) + (teZ - leZ) * (teZ - leZ)));

        double localTwistDeg = -Math.Atan2(teZ - leZ, Math.Max(1e-6, teX - leX)) / VortexLattice.ToRadians(1.0);

        double dyNeighbor = Math.Max(1e-4, (etaHi - etaLo) * halfSpanM);
        double qLoZ = 0.5 * (secLo.Upper[12].Z + secLo.Lower[12].Z);
        double qHiZ = 0.5 * (secHi.Upper[12].Z + secHi.Lower[12].Z);
        double dihedralMagRad = Math.Atan2(qHiZ - qLoZ, dyNeighbor);
        double signedDihedralRad = (Math.Abs(clampedEta) < 0.01 ? 0.0 : etaSign) * dihedralMagRad;
        double localDihedralDeg = signedDihedralRad / VortexLattice.ToRadians(1.0);

        double maxThickM = 0.0;
        double minZSec = double.PositiveInfinity;
        double maxZSec = double.NegativeInfinity;
        var upperPts = new List<FlowPoint3D>(sec.Upper.Count);
        var lowerPts = new List<FlowPoint3D>(sec.Lower.Count);
        for (int i = 0; i < sec.Upper.Count; i++)
        {
            var u = sec.Upper[i];
            var l = sec.Lower[i];
            upperPts.Add(new FlowPoint3D(u.X, sliceYM, u.Z));
            lowerPts.Add(new FlowPoint3D(l.X, sliceYM, l.Z));
            double dz = Math.Abs(u.Z - l.Z);
            if (dz > maxThickM) maxThickM = dz;
            if (u.Z < minZSec) minZSec = u.Z;
            if (l.Z < minZSec) minZSec = l.Z;
            if (u.Z > maxZSec) maxZSec = u.Z;
            if (l.Z > maxZSec) maxZSec = l.Z;
        }
        double thicknessRatio = Math.Clamp(maxThickM / chordM, 0.03, 0.30);
        double midZ = 0.5 * (minZSec + maxZSec);

        double lonAlphaDeg = bundle.Provenance.AlphaDeg;
        double betaRad = VortexLattice.ToRadians(yawDeg);
        double cosBeta = Math.Cos(betaRad);
        double sinBeta = Math.Sin(betaRad);

        double stationAngleDeg = stationAlphaDeg?.Invoke(stationEta) ?? double.NaN;
        double lonAlphaRad = VortexLattice.ToRadians(lonAlphaDeg);
        double effAlphaRad = double.IsFinite(stationAngleDeg) ? VortexLattice.ToRadians(stationAngleDeg) : lonAlphaRad;

        double rho = bundle.Provenance.WaterRhoKgPerM3;
        double depthM = Math.Clamp(bundle.Provenance.DepthRefMeters ?? 0.45, 0.05, 5.0);
        double speedMps = bundle.Provenance.SpeedMps;
        double qInf = 0.5 * rho * speedMps * speedMps;
        double deltaP = Math.Max(500.0, StandardAtmospherePa + rho * Gravity * depthM - bundle.Provenance.WaterPvPa);
        double sigmaRef = deltaP / Math.Max(1.0, qInf);

        // The station's wall Cp and shear, read at the chord positions of the drawn section.
        bool hasSeparation = station.HasShearReversal;
        double? sepStartXoc = station.UpperSamples.Concat(station.LowerSamples)
            .Where(s => FlowArtifactExtractor.IsReversed(s, bundle.Cl)).Select(s => (double?)s.XOverC).Min();
        double pressureCl = 0.0;
        var wallGlyphs = new List<LiveSlice2DPressureGlyph>(50);
        var rawCpUp = new double[sec.Upper.Count];
        var rawCpLo = new double[sec.Lower.Count];
        for (int i = 0; i < sec.Upper.Count; i++)
        {
            double xoc = Math.Clamp((sec.Upper[i].X - leX) / chordM, 0.0, 1.0);
            var (cpU, cfUp) = AtChord(station.UpperSamples, xoc);
            var (cpL, cfLo) = AtChord(station.LowerSamples, xoc);
            rawCpUp[i] = cpU;
            rawCpLo[i] = cpL;
            if (i > 0)
                pressureCl += 0.5 * (cpL + rawCpLo[i - 1] - cpU - rawCpUp[i - 1]) * (sec.Upper[i].X - sec.Upper[i - 1].X) / chordM;

            if (i % 2 == 0)
            {
                int iPrev = Math.Max(0, i - 1);
                int iNext = Math.Min(sec.Upper.Count - 1, i + 1);
                double txU = sec.Upper[iNext].X - sec.Upper[iPrev].X;
                double tzU = sec.Upper[iNext].Z - sec.Upper[iPrev].Z;
                double lenU = Math.Max(1e-6, Math.Sqrt(txU * txU + tzU * tzU));
                // Outward normal on upper surface points +Z / -X
                double nxU = -tzU / lenU;
                double nzU = txU / lenU;
                if (nzU < 0) { nxU = -nxU; nzU = -nzU; }
                wallGlyphs.Add(new LiveSlice2DPressureGlyph(sec.Upper[i].X, sec.Upper[i].Z, xoc, nxU, nzU, cpU, cfUp, IsUpper: true));

                double txL = sec.Lower[iNext].X - sec.Lower[iPrev].X;
                double tzL = sec.Lower[iNext].Z - sec.Lower[iPrev].Z;
                double lenL = Math.Max(1e-6, Math.Sqrt(txL * txL + tzL * tzL));
                // Outward normal on lower surface points -Z
                double nxL = tzL / lenL;
                double nzL = -txL / lenL;
                if (nzL > 0) { nxL = -nxL; nzL = -nzL; }
                wallGlyphs.Add(new LiveSlice2DPressureGlyph(sec.Lower[i].X, sec.Lower[i].Z, xoc, nxL, nzL, cpL, cfLo, IsUpper: false));
            }
        }

        // Sectional forces at quarter-chord aerodynamic center
        int qIdx = sec.Upper.Count / 4;
        double acX = 0.5 * (sec.Upper[qIdx].X + sec.Lower[qIdx].X);
        double acZ = 0.5 * (sec.Upper[qIdx].Z + sec.Lower[qIdx].Z);

        double liftPerM = force?.LiftPerMeterN ?? double.NaN, dragPerM = force?.DragPerMeterN ?? double.NaN;
        double resultantPerM = Math.Sqrt(liftPerM * liftPerM + dragPerM * dragPerM);
        double crossflowSidePerM = -liftPerM * Math.Sin(signedDihedralRad);

        double cosLon = Math.Cos(lonAlphaRad);
        double sinLon = Math.Sin(lonAlphaRad);
        double liftDirX = -sinLon;
        double liftDirZ = cosLon;
        double dragDirX = cosLon;
        double dragDirZ = sinLon;
        double glideLd = liftPerM / dragPerM;

        var forces = new LiveSlice2DForceBreakdown(
            AnchorX: acX,
            AnchorZ: acZ,
            EffectiveAlphaDeg: stationAngleDeg,
            PitchDeg: pitchDeg,
            YawDeg: yawDeg,
            LocalTwistDeg: localTwistDeg,
            LocalDihedralDeg: localDihedralDeg,
            LiftPerMeterN: liftPerM,
            DragPerMeterN: dragPerM,
            ResultantPerMeterN: resultantPerM,
            CrossflowSidePerMeterN: crossflowSidePerM,
            LiftDirX: liftDirX,
            LiftDirZ: liftDirZ,
            DragDirX: dragDirX,
            DragDirZ: dragDirZ,
            LocalCl: force?.LocalCl ?? double.NaN,
            LocalCd: force?.LocalCd ?? double.NaN,
            GlideLd: glideLd);

        // 2D Fluid Domain Grid (44 x 28) surrounding the slice section
        double domMinX = leX - 0.45 * chordM;
        double domMaxX = teX + 0.90 * chordM;
        double halfWinZ = Math.Max(0.56 * chordM, 1.8 * maxThickM);
        double domMinZ = midZ - halfWinZ;
        double domMaxZ = midZ + halfWinZ;
        double stepX = (domMaxX - domMinX) / (DefaultGridNx - 1);
        double stepZ = (domMaxZ - domMinZ) / (DefaultGridNz - 1);

        var gridCells = new List<LiveSlice2DCell>(DefaultGridNx * DefaultGridNz);
        double uFreeX = cosLon * cosBeta;
        double uFreeZ = sinLon * cosBeta;
        double uFreeY = -sinBeta;

        for (int iz = 0; iz < DefaultGridNz; iz++)
        {
            double z = domMinZ + iz * stepZ;
            for (int ix = 0; ix < DefaultGridNx; ix++)
            {
                double x = domMinX + ix * stepX;
                bool inside = IsPointInsideSection(x, z, sec, leX, teX, chordM, out double zUpAtX, out double zLoAtX, out int chordIdx);
                if (inside)
                {
                    gridCells.Add(new LiveSlice2DCell(x, z, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, sigmaRef + 1.0, IsInsideFoil: true));
                    continue;
                }

                var (ux, uz, uy, cp, vort) = Evaluate2DFluidPoint(
                    x, z, sliceYM, leX, teX, leZ, teZ, chordM, maxThickM,
                    uFreeX, uFreeZ, uFreeY, effAlphaRad, pressureCl,
                    hasSeparation, sepStartXoc ?? 0.85,
                    zUpAtX, zLoAtX, chordIdx, rawCpUp, rawCpLo, absEta, etaSign,
                    gpuFieldSampler);

                double spd = Math.Sqrt(ux * ux + uz * uz + uy * uy);
                double cavMargin = sigmaRef + cp;
                gridCells.Add(new LiveSlice2DCell(
                    X: x,
                    Z: z,
                    UxRatio: ux,
                    UzRatio: uz,
                    UyCrossflowRatio: uy,
                    SpeedRatio: Math.Clamp(spd, 0.0, 2.35),
                    Cp: Math.Clamp(cp, -4.6, 1.12),
                    VorticityNorm: Math.Clamp(vort, 0.0, 1.0),
                    CavitationMargin: cavMargin,
                    IsInsideFoil: false));
            }
        }

        // Trace 16 smooth 2D streamlines across the 2D grid
        var streamlines2D = Trace2DStreamlines(gridCells, domMinX, domMaxX, domMinZ, domMaxZ, stepX, stepZ, sec, leX, teX, chordM, uFreeX, uFreeZ);

        // Build animated 2D GPU comet trails (slicing 3D GPU trails near sliceYM + phase-advected 2D slice tracers)
        var comets2D = Build2DCometTrails(trails3D, streamlines2D, sliceYM, halfSpanM, domMinX, domMaxX, domMinZ, domMaxZ, phase);

        bool isLiveGpu = bundle.IsLiveGpuSimulation || gpuFieldSampler is not null;
        string badge = isLiveGpu
            ? LiveGpuProvenance.CompactBadgeLabel
            : (!bundle.IsLocalSynthesis
                ? SolvedBadge
                : "Local coupled section preview");
        string resolvedProfile = !string.IsNullOrWhiteSpace(profileIdHint)
            ? profileIdHint
            : (bundle.SectionSlices.MinBy(s => Math.Abs(s.Eta - clampedEta))?.ProfileId ?? "active-station");

        return new LiveSlice2DFluidSnapshot(
            Eta: clampedEta,
            SpanMeters: sliceYM,
            ChordMeters: chordM,
            ThicknessRatio: thicknessRatio,
            ProfileId: resolvedProfile,
            ProvenanceBadge: badge,
            IsLiveGpu: isLiveGpu,
            SpeedKnots: speedMps / KnotsToMps,
            AlphaDeg: lonAlphaDeg - pitchDeg,
            PitchDeg: pitchDeg,
            YawDeg: yawDeg,
            SigmaRef: sigmaRef,
            MinCp: minCp,
            MinVCritKnots: station.MinVCritKnots,
            HasSeparation: hasSeparation,
            SeparationStartXOverC: sepStartXoc,
            UpperContour: upperPts,
            LowerContour: lowerPts,
            GridNx: DefaultGridNx,
            GridNz: DefaultGridNz,
            DomainMinX: domMinX,
            DomainMaxX: domMaxX,
            DomainMinZ: domMinZ,
            DomainMaxZ: domMaxZ,
            GridCells: gridCells,
            Streamlines2D: streamlines2D,
            CometTrails2D: comets2D,
            WallPressureGlyphs: wallGlyphs,
            Forces: forces)
        {
            DepthRefMeters = bundle.Provenance.DepthRefMeters
        };
    }

    private static (double Ux, double Uz, double Uy, double Cp, double Vort) Evaluate2DFluidPoint(
        double x,
        double z,
        double sliceYM,
        double leX,
        double teX,
        double leZ,
        double teZ,
        double chordM,
        double maxThickM,
        double uFreeX,
        double uFreeZ,
        double uFreeY,
        double effAlphaRad,
        double localCl,
        bool hasSeparation,
        double sepStartXoc,
        double zUpAtX,
        double zLoAtX,
        int chordIdx,
        double[] rawCpUp,
        double[] rawCpLo,
        double absEta,
        double etaSign,
        Func<double, double, double, (double Ux, double Uy, double Uz, double Cp, double VortNorm, bool Valid)>? gpuFieldSampler)
    {
        // Analytical coupled circulation + thickness doublet + boundary-layer/wake shear model around exact 2D contour
        double acX = leX + 0.25 * (teX - leX);
        double acZ = leZ + 0.25 * (teZ - leZ);
        double dxAc = x - acX;
        double dzAc = z - acZ;
        double rSq = dxAc * dxAc + dzAc * dzAc + 0.025 * chordM * chordM;
        double gammaNorm = localCl / (2.0 * Math.PI); // Gamma / (2*pi*U_inf*c)

        // Bound vortex velocity perturbation
        double dvCircX = gammaNorm * chordM * (dzAc / rSq);
        double dvCircZ = -gammaNorm * chordM * (dxAc / rSq);

        // Leading-edge stagnation & thickness displacement doublet
        double midX = leX + 0.38 * chordM;
        double midZ = 0.5 * (leZ + teZ);
        double dxMid = x - midX;
        double dzMid = z - midZ;
        double rMidSq = Math.Max(0.015 * chordM * chordM, dxMid * dxMid + dzMid * dzMid);
        double doubletStrength = 0.18 * maxThickM * chordM;
        double dvThickX = doubletStrength * (dzMid * dzMid - dxMid * dxMid) / (rMidSq * rMidSq) * (chordM * 0.35);
        double dvThickZ = -doubletStrength * (2.0 * dxMid * dzMid) / (rMidSq * rMidSq) * (chordM * 0.35);

        double ux = uFreeX + dvCircX + dvThickX;
        double uz = uFreeZ + dvCircZ + dvThickZ;
        double uy = uFreeY + etaSign * localCl * 0.14 * Math.Pow(absEta, 2.2) * Math.Exp(-Math.Abs(dzAc) / (0.25 * chordM));

        // Near-wall pressure & tangential speed coupling directly to the solved upper/lower section Cp(x/c)
        double cp;
        double vort = 0.04;
        if (x >= leX - 0.06 * chordM && x <= teX + 0.04 * chordM)
        {
            bool above = z >= 0.5 * (zUpAtX + zLoAtX);
            double distWall = above ? Math.Max(0.0, z - zUpAtX) : Math.Max(0.0, zLoAtX - z);
            double decay = Math.Exp(-distWall / Math.Max(0.004, 0.18 * chordM));
            double wallCp = above ? rawCpUp[chordIdx] : rawCpLo[chordIdx];
            double bernoulliCp = 1.0 - (ux * ux + uz * uz + uy * uy);
            cp = decay * wallCp + (1.0 - decay) * bernoulliCp;

            double wallSpeed = Math.Sqrt(Math.Max(0.04, 1.0 - wallCp));
            int i0 = Math.Max(0, chordIdx - 1);
            int i1 = Math.Min(rawCpUp.Length - 1, chordIdx + 1);
            double tx = 1.0, tz = 0.0;
            if (i1 > i0)
            {
                tx = 1.0;
                tz = ((teZ - leZ) / chordM);
                double tLen = Math.Sqrt(tx * tx + tz * tz);
                tx /= tLen;
                tz /= tLen;
            }
            double blDecay = Math.Exp(-distWall / Math.Max(0.002, 0.055 * chordM));
            ux = (1.0 - 0.65 * blDecay) * ux + 0.65 * blDecay * wallSpeed * tx;
            uz = (1.0 - 0.65 * blDecay) * uz + 0.65 * blDecay * wallSpeed * tz;
            vort = Math.Clamp(0.75 * blDecay * Math.Abs(wallSpeed - 0.85) + 0.06, 0.02, 1.0);

            double xoc = (x - leX) / chordM;
            if (hasSeparation && above && xoc >= sepStartXoc && distWall < 0.08 * chordM)
            {
                double bubble = Math.Exp(-distWall / (0.035 * chordM)) * Math.Clamp((xoc - sepStartXoc) / 0.25, 0.1, 1.0);
                ux *= (1.0 - 1.18 * bubble);
                vort = Math.Clamp(vort + 0.65 * bubble, 0.0, 1.0);
            }
        }
        else
        {
            cp = 1.0 - (ux * ux + uz * uz + uy * uy);
        }

        // Trailing-edge viscous wake velocity deficit & shear layer vorticity
        if (x > teX)
        {
            double wakeX = (x - teX) / chordM;
            double wakeCenterZ = teZ + (x - teX) * Math.Tan(effAlphaRad * 0.55);
            double wakeHalfWidth = Math.Max(0.003, (0.035 + 0.11 * Math.Sqrt(wakeX)) * chordM);
            double dzWake = (z - wakeCenterZ) / wakeHalfWidth;
            double wakeGaussian = Math.Exp(-dzWake * dzWake);
            double deficit = Math.Clamp(0.28 / Math.Sqrt(1.0 + 1.8 * wakeX), 0.05, 0.65) * wakeGaussian;
            ux *= (1.0 - deficit);
            uz *= (1.0 - 0.5 * deficit);
            double shearVort = Math.Abs(2.0 * dzWake * wakeGaussian) * 0.45 / Math.Sqrt(1.0 + 0.9 * wakeX);
            vort = Math.Clamp(Math.Max(vort, shearVort), 0.0, 1.0);
        }

        // Couple the velocity of the live 3D GPU LBM field when active; its pressure never enters the Cp or the cavitation margin (Ruling 385 D3) (blending far/mid-field transient LBM waves & crossflow swirl!)
        if (gpuFieldSampler is not null)
        {
            var g = gpuFieldSampler(x, sliceYM, z);
            if (g.Valid)
            {
                double distFoil = x >= leX && x <= teX
                    ? Math.Min(Math.Abs(z - zUpAtX), Math.Abs(z - zLoAtX))
                    : Math.Sqrt(Math.Min((x - leX) * (x - leX) + (z - leZ) * (z - leZ), (x - teX) * (x - teX) + (z - teZ) * (z - teZ)));
                // Weight exact 2D contour boundary layer near the sub-voxel foil skin, and transition to live 3D GPU LBM wake/crossflow away from wall.
                double wGpu = Math.Clamp(distFoil / Math.Max(0.008, 0.22 * chordM), 0.22, 0.68);
                ux = (1.0 - wGpu) * ux + wGpu * g.Ux;
                uz = (1.0 - wGpu) * uz + wGpu * g.Uz;
                uy = (1.0 - wGpu) * uy + wGpu * g.Uy;
                vort = Math.Clamp(Math.Max(vort * 0.85, g.VortNorm), 0.0, 1.0);
            }
        }

        return (ux, uz, uy, cp, vort);
    }

    private static List<LiveParticleTrail3D> Trace2DStreamlines(
        IReadOnlyList<LiveSlice2DCell> grid,
        double minX,
        double maxX,
        double minZ,
        double maxZ,
        double stepX,
        double stepZ,
        PlacedSection sec,
        double leX,
        double teX,
        double chordM,
        double fallbackUx,
        double fallbackUz)
    {
        var lines = new List<LiveParticleTrail3D>(16);
        double ds = 0.032 * chordM;
        int seedCount = 16;

        for (int s = 0; s < seedCount; s++)
        {
            double frac = (s + 0.5) / seedCount;
            // Concentrate extra streamlines near the airfoil stagnation / boundary-layer corridor
            double signed = 2.0 * frac - 1.0;
            double shaped = 0.5 + 0.46 * Math.Sign(signed) * Math.Pow(Math.Abs(signed), 1.25);
            double px = minX + 0.02 * chordM;
            double pz = minZ + shaped * (maxZ - minZ);

            var pts = new List<FlowPoint3D>(56);
            double sumSpd = 0.0;
            for (int step = 0; step < 56; step++)
            {
                if (px > maxX || px < minX - 0.05 * chordM || pz < minZ || pz > maxZ)
                    break;

                var (vx0, vz0, spd0) = Sample2DGridVelocity(grid, minX, minZ, stepX, stepZ, px, pz, fallbackUx, fallbackUz);
                pts.Add(new FlowPoint3D(px, 0.0, pz));
                sumSpd += spd0;

                double mx = px + 0.5 * ds * vx0;
                double mz = pz + 0.5 * ds * vz0;
                var (vx1, vz1, _) = Sample2DGridVelocity(grid, minX, minZ, stepX, stepZ, mx, mz, fallbackUx, fallbackUz);
                px += ds * vx1;
                pz += ds * vz1;

                if (IsPointInsideSection(px, pz, sec, leX, teX, chordM, out double zUp, out double zLo, out _))
                {
                    double zMid = 0.5 * (zUp + zLo);
                    double clear = 0.012 * chordM;
                    pz = pz >= zMid ? zUp + clear : zLo - clear;
                }
            }

            if (pts.Count >= 4)
            {
                double meanSpd = sumSpd / pts.Count;
                lines.Add(new LiveParticleTrail3D(pts, Math.Clamp(meanSpd, 0.15, 2.2), 0.25));
            }
        }

        return lines;
    }

    private static List<LiveParticleTrail3D> Build2DCometTrails(
        IReadOnlyList<LiveParticleTrail3D>? trails3D,
        IReadOnlyList<LiveParticleTrail3D> streamlines2D,
        double sliceYM,
        double halfSpanM,
        double minX,
        double maxX,
        double minZ,
        double maxZ,
        double phase)
    {
        var comets = new List<LiveParticleTrail3D>(36);
        double slabHalfWidth = Math.Max(0.035, 0.16 * halfSpanM);

        if (trails3D is { Count: > 0 })
        {
            foreach (var tr in trails3D)
            {
                if (tr.Points.Count < 3) continue;
                var head = tr.Points[^1];
                if (Math.Abs(head.Y - sliceYM) > slabHalfWidth)
                    continue;
                if (head.X < minX || head.X > maxX || head.Z < minZ || head.Z > maxZ)
                    continue;

                comets.Add(tr);
                if (comets.Count >= 22)
                    break;
            }
        }

        // Guarantee dense, smooth 2D slice comet particles along all streamlines across root-to-tip stations
        for (int i = 0; i < streamlines2D.Count; i++)
        {
            var sl = streamlines2D[i];
            if (sl.Points.Count < 8) continue;
            int spanCount = sl.Points.Count - 5;
            for (int wave = 0; wave < 2; wave++)
            {
                int start = ((int)(phase * 3.5) + i * 7 + wave * (spanCount / 2 + 1)) % Math.Max(1, spanCount);
                int len = Math.Min(6, sl.Points.Count - start);
                if (len < 3) continue;
                var seg = new List<FlowPoint3D>(len);
                for (int k = 0; k < len; k++)
                    seg.Add(sl.Points[start + k]);
                comets.Add(new LiveParticleTrail3D(seg, sl.SpeedRatio, sl.VorticityNorm));
            }
        }

        return comets;
    }

    private static (double Vx, double Vz, double Speed) Sample2DGridVelocity(
        IReadOnlyList<LiveSlice2DCell> grid,
        double minX,
        double minZ,
        double stepX,
        double stepZ,
        double x,
        double z,
        double fallbackUx,
        double fallbackUz)
    {
        double fx = (x - minX) / Math.Max(1e-6, stepX);
        double fz = (z - minZ) / Math.Max(1e-6, stepZ);
        if (fx < 0 || fx > DefaultGridNx - 1 || fz < 0 || fz > DefaultGridNz - 1)
            return (fallbackUx, fallbackUz, 1.0);

        int x0 = Math.Clamp((int)fx, 0, DefaultGridNx - 2);
        int z0 = Math.Clamp((int)fz, 0, DefaultGridNz - 2);
        double tx = Math.Clamp(fx - x0, 0.0, 1.0);
        double tz = Math.Clamp(fz - z0, 0.0, 1.0);

        double sx = 0, sz = 0, ss = 0, sw = 0;
        for (int dz = 0; dz <= 1; dz++)
        {
            for (int dx = 0; dx <= 1; dx++)
            {
                var c = grid[(z0 + dz) * DefaultGridNx + (x0 + dx)];
                if (c.IsInsideFoil) continue;
                double w = (dx == 1 ? tx : (1.0 - tx)) * (dz == 1 ? tz : (1.0 - tz));
                sx += w * c.UxRatio;
                sz += w * c.UzRatio;
                ss += w * c.SpeedRatio;
                sw += w;
            }
        }

        if (sw < 1e-4)
            return (fallbackUx, fallbackUz, 1.0);

        double ux = sx / sw;
        double uz = sz / sw;
        double len = Math.Sqrt(ux * ux + uz * uz);
        if (len < 1e-4)
            return (fallbackUx, fallbackUz, 1.0);
        return (ux / len, uz / len, ss / sw);
    }

    private static bool IsPointInsideSection(
        double x,
        double z,
        PlacedSection sec,
        double leX,
        double teX,
        double chordM,
        out double zUp,
        out double zLo,
        out int nearestIdx)
    {
        int n = sec.Upper.Count;
        double u = Math.Clamp((x - leX) / Math.Max(1e-6, chordM), 0.0, 1.0);
        double f = u * (n - 1);
        int i0 = Math.Clamp((int)f, 0, n - 2);
        int i1 = i0 + 1;
        double t = Math.Clamp(f - i0, 0.0, 1.0);
        nearestIdx = t < 0.5 ? i0 : i1;

        zUp = sec.Upper[i0].Z + t * (sec.Upper[i1].Z - sec.Upper[i0].Z);
        zLo = sec.Lower[i0].Z + t * (sec.Lower[i1].Z - sec.Lower[i0].Z);
        if (zUp < zLo)
            (zUp, zLo) = (zLo, zUp);

        if (x < leX || x > teX)
            return false;
        return z <= zUp && z >= zLo;
    }

    /// <summary>The station's Cp and wall shear at <paramref name="xoc"/>, between its own samples in order of x/c.</summary>
    private static (double Cp, double CfX) AtChord(IReadOnlyList<FlowSurfaceSample> ordered, double xoc)
    {
        for (int i = 0; i < ordered.Count; i++)
        {
            if (xoc > ordered[i].XOverC) continue;
            if (i == 0) return (ordered[0].Cp, ordered[0].CfX);
            var (a, b) = (ordered[i - 1], ordered[i]);
            double span = b.XOverC - a.XOverC;
            double t = span > 1e-9 ? (xoc - a.XOverC) / span : 0.0;
            return (a.Cp + t * (b.Cp - a.Cp), a.CfX + t * (b.CfX - a.CfX));
        }
        return (ordered[^1].Cp, ordered[^1].CfX);
    }
}
