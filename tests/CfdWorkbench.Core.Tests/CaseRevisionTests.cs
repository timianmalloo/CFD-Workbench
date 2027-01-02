using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// FR-070 and FR-076: the mesh hash and the run key name the settings, not the text the code writes from them, so a changed
/// template needs a bumped revision. Each pin ties one template's text to its revision: a change to the text fails here until
/// the revision is bumped and the pin is renewed. The text is hashed with its numbers at six digits, because the last digits
/// of Math.Pow may differ between x64 and ARM64; that is also why the keys carry a revision and not the text's hash.
/// </summary>
internal static partial class CaseRevisionTests
{
    internal static void Run()
    {
        Check("CaseRevision_EmittedText_PinnedToItsRevision", TextPinned);
        Check("CaseRevision_RunKeyNamesTheEmitter_MeshHashTheMesher", HashesNameTheRevision);
        Check("StructuredWing_NonOrthogonalCorrection_NotCapped", CorrectionNotCapped);
    }

    private static readonly string[] MeshFiles = ["system/blockMeshDict", "system/snappyHexMeshDict", OpenFoamCaseEmitter.CfMeshDictPath,
        GmshCase.GeoPath, StructuredCase.DictPath];

    private static TypedCaseModel Wing(MeshGenerator mesher)
    {
        var sample = CfdRunModelTests.SampleCase();
        return sample with { Mesh = sample.EffectiveMesh with { Mesher = mesher } };
    }

    private static void TextPinned()
    {
        // Every file that is not a mesher's own, for the 2D section and the 3D wing: the stop rule, the schemes, the solver
        // settings, the fields, the decomposition.
        string solve = string.Concat(new[] { SectionCaseTests.SectionModel(), Wing(MeshGenerator.Structured) }
            .SelectMany(m => OpenFoamCaseEmitter.EmitCaseFiles(m).Where(f => !MeshFiles.Contains(f.Key)).Select(f => f.Key + "\n" + f.Value)));
        var found = new List<string> { Pin("solve", OpenFoamCaseEmitter.Revision, solve) };
        foreach (var mesher in Enum.GetValues<MeshGenerator>())
        {
            var model = mesher == MeshGenerator.SectionCGrid ? SectionCaseTests.SectionModel() : Wing(mesher);
            string text = string.Concat(OpenFoamCaseEmitter.EmitCaseFiles(model).Where(f => MeshFiles.Contains(f.Key)).Select(f => f.Key + "\n" + f.Value));
            if (text.Length == 0) throw new InvalidOperationException($"{mesher}: no mesh file emitted");
            found.Add(Pin(mesher.ToString(), TypedCaseModel.MesherRevision(mesher), text));
        }
        string[] pinned =
        [
            "solve r3 717f751669fc78bf",
            "SnappyHexMesh r1 fbe8ee3b46341f21",
            "CfMesh r1 0ef83ed3882c1bf2",
            "Gmsh r1 f18d4abd31cc34c9",
            "SectionCGrid r1 86aa5f58b1e332ee",
            "Structured r5 a746d93787d088d6",
            "ClosingTip r1 2da8a6ec96ff8928"
        ];
        var changed = found.Except(pinned).ToArray();
        if (changed.Length > 0)
            throw new InvalidOperationException("the emitted text is not its revision's: bump the revision, then renew the pin. Now: " + string.Join(" | ", changed));
        Equal(pinned.Length, found.Count);
    }

    /// <summary>
    /// The cap (limited corrected 0.5) held a tapered wing's pressure residual at 1.4e-4 from iteration 200 to 2000 (run 76b94d00,
    /// docs/proof/fr077-speed-range). The closing-tip mesh was solved without it. The other meshers keep it because they were not tried without it (FR-085).
    /// </summary>
    private static void CorrectionNotCapped()
    {
        foreach (var mesher in Enum.GetValues<MeshGenerator>())
        {
            var model = mesher == MeshGenerator.SectionCGrid ? SectionCaseTests.SectionModel() : Wing(mesher);
            string schemes = OpenFoamCaseEmitter.EmitCaseFiles(model)["system/fvSchemes"];
            int capped = schemes.Split("limited corrected 0.5;").Length - 1, full = schemes.Split(" corrected;").Length - 1;
            Equal(mesher is MeshGenerator.Structured or MeshGenerator.ClosingTip ? (0, 2) : (2, 0), (capped, full), $"{mesher}: capped and full corrections");
        }
    }

    private static string Pin(string name, int revision, string text) =>
        $"{name} r{revision} {Identity.Blake3(Encoding.UTF8.GetBytes(NumberPattern().Replace(text, m => SixDigits(m.Value))))[..16]}";

    private static string SixDigits(string number)
    {
        double v = double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);
        return Math.Abs(v) < 1e-12 ? "0" : v.ToString("G6", CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"(?<![\w.])-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?(?![\w.])")]
    private static partial Regex NumberPattern();

    private static void HashesNameTheRevision()
    {
        // Both hashes as they were while no revision was in them (recorded 2026-12-13 at 4b26efe8). The stop rule changed twice
        // under that one case hash (FR-066, FR-075).
        var wing = Wing(MeshGenerator.SnappyHexMesh);
        Equal(false, wing.ComputeCaseModelHash() == "2bb6fd75b427e67de795fc8846fe8202a592d7c670a55f1cb8c86e5124932075",
            "the emitter's revision is part of the case hash");
        Equal("a3b232eeebe463ffc4cafc2eaac16105be22645407dd8f4203bc4b30015b2608", wing.ComputeMeshHash(),
            "a mesher still at revision 1 keeps its mesh hash, so saved runs stay comparable");
    }
}
