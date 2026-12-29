using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Core.Studio;

/// <summary>
/// P12: the wall treatment in words, beside every y+ value. A y+ of 2 is a fault on a wall-resolved mesh and in range under the Spalding
/// wall law, so the number alone says neither.
/// </summary>
public static class WallTreatmentText
{
    public const string NotRecorded = "wall treatment not recorded"; // COPY-1914

    public static string Of(WallTreatmentKind? treatment) => treatment switch
    {
        WallTreatmentKind.WallResolved => "wall-resolved", // COPY-1915
        WallTreatmentKind.SpaldingAllYPlus => "Spalding wall law", // COPY-1916
        WallTreatmentKind.WallFunction => "wall function", // COPY-1917
        _ => NotRecorded
    };

    /// <summary>The words for the branch a mesh gate recorded (<see cref="MeshGateResult.Branch"/>).</summary>
    public static string OfBranch(string? branch) => Of(branch switch
    {
        "wall-resolved" => WallTreatmentKind.WallResolved,
        "spalding-all-yplus" => WallTreatmentKind.SpaldingAllYPlus,
        "wall-function" => WallTreatmentKind.WallFunction,
        _ => null
    });
}
