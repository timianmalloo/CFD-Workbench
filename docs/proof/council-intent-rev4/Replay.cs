#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
#:property PublishAot=false
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Core.Notebook;

var sources = args.Length == 0 ? new[] {
    "I want tapered outline with tip chord less than 20% of root chord\nTip must be rounded at leading edge, can be rounded at trailing edge as well",
    "I want tapered outline with tip chord less than 20% of root chord\nTip style must be \"rounded\""
} : args.Select(File.ReadAllText).ToArray();
foreach (var text in sources)
{
    var parsed = StudioBriefExtractor.ExtractFromPlainText(text);
    var taper = parsed.Document.FindConstraint("taper")!;
    Console.WriteLine($"length={text.Length} sanitizedEqual={CouncilContextPacketBuilder.SanitizeUserPrompt(text)==text} taper={taper.Comparator} {taper.Quantity?.Value} {taper.Priority?.Kind} {taper.Priority?.Weight}");
    Console.WriteLine(string.Join(", ", parsed.SummaryParts));
    var brief = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 90, 8,
        [10, 15, 20], MaxSpanM: 0.94, TargetAreaM2: 0.08, Taper: taper.Quantity?.Value, RawUserPrompt: text));
    Console.WriteLine($"brief={brief.BriefBlake3} taper={brief.EstimatedTaper}");
    int controls = 0;
    foreach (var wing in new OfflineWingStrategist().Strategize(brief, candidateCount: 4).Candidates)
    {
        var dsl = Encoding.UTF8.GetString(WingReportModels.DecodeChunks(wing.FoilDslBase64Chunks));
        Console.WriteLine(FormattableString.Invariant($"{wing.PlanformOutline} {wing.TipChordMeters/wing.RootChordMeters:F6} corners={dsl.Contains("corners ")} cap={dsl.Contains("tip rounded")} {wing.SourceBlake3}"));
        if (wing.TipChordMeters / wing.RootChordMeters >= 0.2) continue;
        // Change only the leading outline corner in this generated metre-based fixture.
        const string boundary = "  }\n  dihedral cv";
        if (!dsl.Contains(boundary) || !dsl.Contains("units m\n") || dsl.Contains("corners "))
            throw new InvalidOperationException("The fixture changed. Recheck the planform boundary.");
        var changed = dsl.Replace(boundary, "    corners { leading 0.002 }\n" + boundary);
        var parsedWing = FoilSource.Parse(Encoding.UTF8.GetBytes(changed));
        var geometry = Geometry.Assess(parsedWing);
        var (root, _) = FoilSource.RootAndTipChords(parsedWing.Source);
        var state = TipCornerState.Of(parsedWing.Source)!;
        var flat = state.FlatTipEdgeMeters ?? throw new InvalidOperationException("Missing tip edge");
        Console.WriteLine(FormattableString.Invariant($"control parsed={parsedWing.IsParsed} status={geometry.Status} leadingMm={state.LeadingRadiusMeters*1000} cornerRatio={state.CornerChordMeters/root:F6} flatRatio={flat/root:F6} surfaceChanged={parsedWing.SurfaceHash != wing.SurfaceHash}"));
        if (geometry.Status != GeometryStatus.Certified || parsedWing.SurfaceHash == wing.SurfaceHash ||
            state.LeadingRadiusMeters != 0.002 || Math.Max(state.CornerChordMeters, flat) / root >= 0.2)
            throw new InvalidOperationException("The control did not demonstrate the two clauses.");
        var input = new AssistantValidationInput(AssistantArea.Setup, AssistantProposalKind.WingStrategy);
        foreach (var name in new[] { "tipStyle", "foilDsl" })
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string,string>
                { ["kind"]="wing-strategy", [name]= name == "tipStyle" ? "rounded" : changed });
            var reason = AssistantValidators.ValidateWingStrategy(json, input).Reason;
            Console.WriteLine($"{name} first response check: {reason}");
            if (reason != "extra-field:" + name)
                throw new InvalidOperationException("The reviewed response boundary changed.");
        }
        controls++;
    }
    if (controls == 0) throw new InvalidOperationException("No below-limit candidate exercised the geometry control.");
}
