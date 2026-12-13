using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>The five multi-view camera presets mapped to keys 1–5 (ADR-0016).</summary>
public enum StudioCameraPreset
{
    Iso,
    Top,
    Side,
    Front,
    Back
}

/// <summary>One 3D world point projected into viewport pixel space.</summary>
public readonly record struct StudioProjectedPoint(
    double ScreenX,
    double ScreenY,
    double EyeDepth,
    double Scale,
    bool IsInFront);

/// <summary>
/// Pure deterministic 3D perspective/orthographic camera in body axes (+x aft, +y starboard, +z up).
/// Supports the five canonical presets (<c>Iso</c>, <c>Top</c>, <c>Side</c>, <c>Front</c>, <c>Back</c>),
/// free pointer/keyboard 3D orbit, bounded zoom, right/shift pan, and exact inverse ray-to-span-rail
/// projection (<see cref="ScreenToSpanEta"/>) for 1:1 direct 3D slice-plane dragging.
/// </summary>
public sealed class StudioCamera3D
{
    public const double MinPitchDeg = -85.0;
    public const double MaxPitchDeg = 89.0;
    public const double MinZoom = 0.45;
    public const double MaxZoom = 4.00;
    public const double MinDistance = 0.35;
    public const double MaxDistance = 25.0;
    public const double MinSliceEta = -0.96;
    public const double MaxSliceEta = 0.96;
    public const double PointerYawDegPerPixel = 0.55;
    public const double PointerPitchDegPerPixel = 0.45;
    public const double KeyboardYawStepDeg = 8.0;
    public const double KeyboardPitchStepDeg = 6.0;

    private const double DegToRad = Math.PI / 180.0;

    private StudioCamera3D(
        StudioCameraPreset preset,
        bool isFreeOrbit,
        bool isOrthographic,
        double yawDeg,
        double pitchDeg,
        double distance,
        double zoom,
        double referenceHalfSpan,
        FlowPoint3D target,
        FlowPoint3D homeTarget)
    {
        Preset = preset;
        IsFreeOrbit = isFreeOrbit;
        IsOrthographic = isOrthographic;
        YawDeg = WrapYaw(yawDeg);
        PitchDeg = Math.Clamp(pitchDeg, MinPitchDeg, MaxPitchDeg);
        Distance = Math.Clamp(distance, MinDistance, MaxDistance);
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        ReferenceHalfSpan = Math.Max(0.10, referenceHalfSpan);
        Target = target;
        HomeTarget = homeTarget;

        double az = YawDeg * DegToRad;
        double el = PitchDeg * DegToRad;
        double cosAz = Math.Cos(az);
        double sinAz = Math.Sin(az);
        double cosEl = Math.Cos(el);
        double sinEl = Math.Sin(el);

        EyeDirection = new FlowPoint3D(cosEl * cosAz, cosEl * sinAz, sinEl);
        Forward = new FlowPoint3D(-EyeDirection.X, -EyeDirection.Y, -EyeDirection.Z);
        Right = new FlowPoint3D(-sinAz, cosAz, 0.0);
        Up = new FlowPoint3D(-sinEl * cosAz, -sinEl * sinAz, cosEl);
    }

    public StudioCameraPreset Preset { get; }
    public bool IsFreeOrbit { get; }
    public bool IsOrthographic { get; }
    public double YawDeg { get; }
    public double PitchDeg { get; }
    public double Distance { get; }
    public double Zoom { get; }
    public double ReferenceHalfSpan { get; }
    public FlowPoint3D Target { get; }
    public FlowPoint3D HomeTarget { get; }

    /// <summary>Unit vector from target toward the eye.</summary>
    public FlowPoint3D EyeDirection { get; }

    /// <summary>Unit viewing direction from the eye toward the target.</summary>
    public FlowPoint3D Forward { get; }

    /// <summary>Unit screen-right basis vector in world coordinates.</summary>
    public FlowPoint3D Right { get; }

    /// <summary>Unit screen-up basis vector in world coordinates.</summary>
    public FlowPoint3D Up { get; }

    public static StudioCameraPreset? PresetFromKey(int digit) =>
        digit switch
        {
            1 => StudioCameraPreset.Iso,
            2 => StudioCameraPreset.Top,
            3 => StudioCameraPreset.Side,
            4 => StudioCameraPreset.Front,
            5 => StudioCameraPreset.Back,
            _ => null
        };

    public static StudioCamera3D FromPreset(
        StudioCameraPreset preset,
        double? referenceHalfSpan = null,
        FlowPoint3D? target = null)
    {
        double halfSpan = Math.Max(0.10, referenceHalfSpan ?? 0.50);
        var center = target ?? new FlowPoint3D(0.0, 0.0, 0.0);
        double defaultDistance = Math.Clamp(halfSpan * 6.5, 1.5, 20.0);

        return preset switch
        {
            StudioCameraPreset.Iso => new StudioCamera3D(
                StudioCameraPreset.Iso, isFreeOrbit: false, isOrthographic: false,
                yawDeg: -38.0, pitchDeg: 28.0, distance: defaultDistance, zoom: 1.08,
                referenceHalfSpan: halfSpan, target: center, homeTarget: center),

            StudioCameraPreset.Top => new StudioCamera3D(
                StudioCameraPreset.Top, isFreeOrbit: false, isOrthographic: true,
                yawDeg: 0.0, pitchDeg: 89.0, distance: defaultDistance, zoom: 1.04,
                referenceHalfSpan: halfSpan, target: center, homeTarget: center),

            StudioCameraPreset.Side => new StudioCamera3D(
                StudioCameraPreset.Side, isFreeOrbit: false, isOrthographic: true,
                yawDeg: -90.0, pitchDeg: 0.0, distance: defaultDistance, zoom: 1.80,
                referenceHalfSpan: halfSpan, target: center, homeTarget: center),

            StudioCameraPreset.Front => new StudioCamera3D(
                StudioCameraPreset.Front, isFreeOrbit: false, isOrthographic: true,
                yawDeg: 180.0, pitchDeg: 6.0, distance: defaultDistance, zoom: 1.08,
                referenceHalfSpan: halfSpan, target: center, homeTarget: center),

            StudioCameraPreset.Back => new StudioCamera3D(
                StudioCameraPreset.Back, isFreeOrbit: false, isOrthographic: true,
                yawDeg: 0.0, pitchDeg: 6.0, distance: defaultDistance, zoom: 1.08,
                referenceHalfSpan: halfSpan, target: center, homeTarget: center),

            _ => FromPreset(StudioCameraPreset.Iso, halfSpan, center)
        };
    }

    public StudioCamera3D WithPreset(StudioCameraPreset preset) =>
        FromPreset(preset, ReferenceHalfSpan, HomeTarget);

    public StudioCamera3D FitToBounds(FlowPoint3D min, FlowPoint3D max)
    {
        var center = new FlowPoint3D(
            0.5 * (min.X + max.X),
            0.5 * (min.Y + max.Y),
            0.5 * (min.Z + max.Z));
        double halfY = 0.5 * Math.Abs(max.Y - min.Y);
        double halfX = 0.5 * Math.Abs(max.X - min.X);
        double halfZ = 0.5 * Math.Abs(max.Z - min.Z);
        double refHalf = Math.Max(0.10, Math.Max(halfY, Math.Max(halfX, halfZ)));
        double dist = Math.Clamp(refHalf * 6.5, 1.5, 20.0);

        return new StudioCamera3D(
            Preset,
            IsFreeOrbit,
            IsOrthographic,
            YawDeg,
            PitchDeg,
            dist,
            Zoom,
            refHalf,
            center,
            center);
    }

    public StudioCamera3D Orbit(double deltaYawDeg, double deltaPitchDeg)
    {
        if (!double.IsFinite(deltaYawDeg) || !double.IsFinite(deltaPitchDeg))
            return this;

        return new StudioCamera3D(
            Preset,
            isFreeOrbit: true,
            isOrthographic: false,
            yawDeg: YawDeg + deltaYawDeg,
            pitchDeg: PitchDeg + deltaPitchDeg,
            distance: Distance,
            zoom: Zoom,
            referenceHalfSpan: ReferenceHalfSpan,
            target: Target,
            homeTarget: HomeTarget);
    }

    public StudioCamera3D OrbitByPointerDelta(double deltaPx, double deltaPy) =>
        Orbit(-deltaPx * PointerYawDegPerPixel, deltaPy * PointerPitchDegPerPixel);

    public StudioCamera3D ZoomByFactor(double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0.0)
            return this;

        return new StudioCamera3D(
            Preset,
            IsFreeOrbit,
            IsOrthographic,
            YawDeg,
            PitchDeg,
            Distance,
            Zoom * factor,
            ReferenceHalfSpan,
            Target,
            HomeTarget);
    }

    public StudioCamera3D PanByPointerDelta(double deltaPx, double deltaPy, double viewportWidth, double viewportHeight)
    {
        if (!double.IsFinite(deltaPx) || !double.IsFinite(deltaPy))
            return this;

        double worldPerPixel = 1.0 / Math.Max(1.0, BasePixelsPerMeter(viewportWidth, viewportHeight) * Zoom);
        double shiftRight = -deltaPx * worldPerPixel;
        double shiftUp = deltaPy * worldPerPixel;

        var nextTarget = new FlowPoint3D(
            Target.X + shiftRight * Right.X + shiftUp * Up.X,
            Target.Y + shiftRight * Right.Y + shiftUp * Up.Y,
            Target.Z + shiftRight * Right.Z + shiftUp * Up.Z);

        return new StudioCamera3D(
            Preset,
            isFreeOrbit: true,
            isOrthographic: IsOrthographic,
            yawDeg: YawDeg,
            pitchDeg: PitchDeg,
            distance: Distance,
            zoom: Zoom,
            referenceHalfSpan: ReferenceHalfSpan,
            target: nextTarget,
            homeTarget: HomeTarget);
    }

    public StudioCamera3D Reset() => FromPreset(StudioCameraPreset.Iso, ReferenceHalfSpan, HomeTarget);

    public StudioProjectedPoint Project(double x, double y, double z, double viewportWidth, double viewportHeight)
    {
        double w = Math.Max(1.0, viewportWidth);
        double h = Math.Max(1.0, viewportHeight);
        double baseScale = BasePixelsPerMeter(w, h) * Zoom;

        double dx = x - Target.X;
        double dy = y - Target.Y;
        double dz = z - Target.Z;

        double u = dx * Right.X + dy * Right.Y + dz * Right.Z;
        double v = dx * Up.X + dy * Up.Y + dz * Up.Z;
        double eyeZ = dx * EyeDirection.X + dy * EyeDirection.Y + dz * EyeDirection.Z;

        double scale;
        bool inFront;
        if (IsOrthographic)
        {
            scale = baseScale;
            inFront = true;
        }
        else
        {
            double nearFloor = Distance * 0.05;
            double depthFromEye = Distance - eyeZ;
            inFront = depthFromEye > nearFloor;
            scale = baseScale * (Distance / Math.Max(nearFloor, depthFromEye));
        }

        double sx = w * 0.5 + u * scale;
        double sy = h * 0.5 - v * scale;
        return new StudioProjectedPoint(sx, sy, eyeZ, scale, inFront);
    }

    public StudioProjectedPoint Project(FlowPoint3D point, double viewportWidth, double viewportHeight) =>
        Project(point.X, point.Y, point.Z, viewportWidth, viewportHeight);

    /// <summary>
    /// Exact inverse ray-to-span-rail intersection mapping a pointer position (<paramref name="screenX"/>,
    /// <paramref name="screenY"/>) onto normalized span <c>η ∈ [-0.96, +0.96]</c> along the 3D rail
    /// <c>(sliceAnchorX, η * halfSpanMeters, sliceAnchorZ)</c>.
    /// </summary>
    public double ScreenToSpanEta(
        double screenX,
        double screenY,
        double viewportWidth,
        double viewportHeight,
        double halfSpanMeters,
        double sliceAnchorX = 0.0,
        double sliceAnchorZ = 0.0)
    {
        double w = Math.Max(1.0, viewportWidth);
        double h = Math.Max(1.0, viewportHeight);
        double halfSpan = Math.Max(1e-4, halfSpanMeters);
        double baseScale = Math.Max(1.0, BasePixelsPerMeter(w, h) * Zoom);

        double uScr = (screenX - w * 0.5) / baseScale;
        double vScr = -(screenY - h * 0.5) / baseScale;

        FlowPoint3D rayOrigin;
        FlowPoint3D rayDir;
        if (IsOrthographic)
        {
            rayOrigin = new FlowPoint3D(
                Target.X + uScr * Right.X + vScr * Up.X + Distance * EyeDirection.X,
                Target.Y + uScr * Right.Y + vScr * Up.Y + Distance * EyeDirection.Y,
                Target.Z + uScr * Right.Z + vScr * Up.Z + Distance * EyeDirection.Z);
            rayDir = Forward;
        }
        else
        {
            rayOrigin = new FlowPoint3D(
                Target.X + Distance * EyeDirection.X,
                Target.Y + Distance * EyeDirection.Y,
                Target.Z + Distance * EyeDirection.Z);
            double px = Target.X + uScr * Right.X + vScr * Up.X - rayOrigin.X;
            double py = Target.Y + uScr * Right.Y + vScr * Up.Y - rayOrigin.Y;
            double pz = Target.Z + uScr * Right.Z + vScr * Up.Z - rayOrigin.Z;
            double len = Math.Sqrt(px * px + py * py + pz * pz);
            rayDir = len > 1e-12
                ? new FlowPoint3D(px / len, py / len, pz / len)
                : Forward;
        }

        // Closest point on 3D span rail A + y * (0, 1, 0) to 3D ray rayOrigin + t * rayDir.
        double b = rayDir.Y;
        double denom = 1.0 - b * b;
        double worldY;
        if (denom > 1e-6)
        {
            double wx = rayOrigin.X - sliceAnchorX;
            double wy = rayOrigin.Y;
            double wz = rayOrigin.Z - sliceAnchorZ;
            double d = rayDir.X * wx + rayDir.Y * wy + rayDir.Z * wz;
            worldY = (wy - b * d) / denom;
        }
        else
        {
            // Pure Side elevation looking straight down the span axis: fall back to smooth horizontal drag.
            worldY = ((screenX - w * 0.5) / Math.Max(80.0, w * 0.36)) * halfSpan;
        }

        return Math.Clamp(worldY / halfSpan, MinSliceEta, MaxSliceEta);
    }

    public double BasePixelsPerMeter(double viewportWidth, double viewportHeight) =>
        Math.Min(Math.Max(1.0, viewportWidth) * 0.38, Math.Max(1.0, viewportHeight) * 0.54) / ReferenceHalfSpan;

    private static double WrapYaw(double yawDeg)
    {
        double wrapped = yawDeg % 360.0;
        if (wrapped > 180.0) wrapped -= 360.0;
        if (wrapped <= -180.0) wrapped += 360.0;
        return wrapped;
    }
}
