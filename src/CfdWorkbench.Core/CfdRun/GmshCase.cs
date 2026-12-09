namespace CfdWorkbench.Core.CfdRun;

/// <summary>Red-first stub (Ruling 315 route b): the Gmsh route is not built yet.</summary>
public static class GmshCase
{
    public const string GeoPath = "constant/triSurface/wing.geo";
    public const string SurfacePath = "constant/triSurface/wing-gmsh.stl";
    public const string SurfaceFileName = "wing-gmsh.stl";
    public const string MeshPath = "constant/wing.msh";

    public static string BuildSurface(byte[] stlMm) => throw new NotImplementedException("Gmsh surface not built");

    public static string BuildGeo(TypedCaseModel model) => throw new NotImplementedException("Gmsh .geo not built");

    public static string SetPatchTypes(string boundary) => throw new NotImplementedException("Gmsh patch types not built");
}
