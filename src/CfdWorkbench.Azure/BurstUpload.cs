using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Azure;

/// <summary>One file of the case, by its path in the case folder.</summary>
public sealed record BurstFile(string Name, byte[] Bytes);

/// <summary>
/// What a run sends besides the job (spec, A2). Everything in it is on a list: the names of the files, each word of an OpenFOAM dictionary, and each
/// field of the foil. A thing that nobody classified is refused here, before anything is sent. The wing's STL and the section's .dat carry the name
/// of the design and the node needs neither, so they are not sent.
/// </summary>
public sealed partial class BurstUpload
{
    private BurstUpload(IReadOnlyList<BurstFile> files) => Files = files;

    public IReadOnlyList<BurstFile> Files { get; }

    /// <summary>The upload of one case: the dictionaries that the model gives, and for a wing its cleaned shape.</summary>
    public static BurstUpload Of(TypedCaseModel model, byte[] acceptedSource)
    {
        ArgumentNullException.ThrowIfNull(model);
        return FromFiles(OpenFoamCaseEmitter.EmitCaseFiles(model), model.Section is null ? acceptedSource : null);
    }

    /// <summary>What the list lacks in one file: the words that nobody classified, or the mark of a file or a letter that nobody did.</summary>
    internal static IEnumerable<string> Unknown(string name, string text)
    {
        if (!Names.Contains(name)) return ["(a file)"];
        if (name == ManifestName) return Word().Matches(text).Select(m => m.Value).Where(v => !Names.Contains(v));
        return text.Any(c => c is > '~' or (< ' ' and not '\n')) ? ["(a letter)"] : Token().Matches(text).Select(m => m.Value).Where(v => char.IsAsciiLetter(v[0]) || v[0] == '_').Where(v => !Words.Contains(v)).Distinct();
    }

    internal static BurstUpload FromFiles(IReadOnlyDictionary<string, string> dictionaries, byte[]? foil)
    {
        // The refusal names neither the file nor the word: both can be a text of the person.
        if (dictionaries.Count == 0 || dictionaries.Any(f => Unknown(f.Key, f.Value).Any()))
            throw new ContractError(AzureCodes.RequestInvalid, "The case holds something that this version does not know, so nothing was sent.");
        var files = dictionaries.Select(f => new BurstFile(f.Key, Encoding.UTF8.GetBytes(f.Value))).ToList();
        if (foil is not null) files.Add(new BurstFile(StructuredCase.FoilPath, CleanFoil.Of(foil)));
        return new BurstUpload(files);
    }

    private const string ManifestName = "cfdw-manifest.json";

    /// <summary>The files of the two cases that a burst run solves: a section with its block mesh, and a wing on the structured mesh.</summary>
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal)
    {
        ManifestName, "system/controlDict", "system/fvSchemes", "system/fvSolution", "system/blockMeshDict", StructuredCase.DictPath, StructuredCase.DecomposeParDictPath,
        "constant/transportProperties", "constant/turbulenceProperties", "0/U", "0/p", "0/nut", "0/nuTilda", "0/k", "0/omega"
    };

    /// <summary>Every name that an upload can have, for its removal.</summary>
    internal static IEnumerable<string> AllNames => [.. Names, StructuredCase.FoilPath, BurstJob.RequestFile];

    /// <summary>Each word that those files hold. A new word of the emitter is refused until somebody has read it and put it here (AzureBurst_Upload_EveryCaseOfTheProduct_Passes names it).</summary>
    private static readonly HashSet<string> Words = new(
        ("Aref C CFD Cd CdSettled Cl ClSettled CofR D FoamFile GAMG Gauss GaussSeidel Newtonian RAS RASModel Ruling SIMPLE SpalartAllmaras T U UResidual "
            + "Workbench a application arc around ascii average blockMeshDict blocks boundary boundaryField bounded calculated case cell cellLimited cellPoint class "
            + "conditions consistent controlDict convergence corrected dat ddtSchemes decomposeParDict deep default deltaT dev2 dictionary dimensions div divSchemes "
            + "downstreamChords dragDir edgeGrading edges empty end endTime equationInitialResidual equations exact faces false farfield fieldFunctionObjects fields "
            + "firstLayerHeight fixedValue forceCoeffs forces format formatOptions freestreamPressure freestreamValue freestreamVelocity frontAndBack functionObject "
            + "functions fvSchemes fvSolution general grad gradSchemes grid groupID hex in inletOutlet inletValue internalField interpolate interpolationScheme "
            + "interpolationSchemes lRef laplacianSchemes lateralHalfSpans libs liftDir limited linear linearUpwind magUInf meshWave method minimum mode nIterStartUp "
            + "nNonOrthogonalCorrectors noSlip none normal nu nuEff nuTilda nuTildaResidual numberOfSubdomains nut object off on one p pResidual patch patches phi "
            + "pitchAxis polyLine printCoeffs product purgeWrite raw refinement relTol relaxationFactors rho rhoInf runTimeControl runTimeModifiable s sampling satisfiedAction "
            + "scale scotch section simpleFoam simulationType smoothSolver smoother snGradSchemes solver solverInfo solvers startFrom startTime steadyState stopAt "
            + "structuredMeshDict surfaceFormat surfaces symmetry symmetryPlane the timeFormat timePrecision timeStep tolerance transportModel transportProperties "
            + "triangulate true turbulence turbulenceProperties type uniform upstreamChords upwind utilityFunctionObjects value version verticalChords vertices "
            + "volScalarField volVectorField wall wallDist wallShearStress window windowType wing wingSurface wingYPlus writeCompression writeControl writeFormat "
            + "writeInterval writePrecision writeTime y yPlus yes zeroGradient").Split(' '), StringComparer.Ordinal);

    // A number first, so that the e of 1e-05 is no word.
    [GeneratedRegex(@"[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?|[A-Za-z_][A-Za-z0-9_]*|.", RegexOptions.CultureInvariant | RegexOptions.Singleline)] private static partial Regex Token();
    [GeneratedRegex(@"[^\[\]"",\s]+", RegexOptions.CultureInvariant)] private static partial Regex Word();
}
