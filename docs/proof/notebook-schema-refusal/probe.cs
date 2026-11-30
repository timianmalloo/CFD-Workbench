#:project ../../../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj
// Investigation probe: Notebook requirement-decomp refusal "unknown field 'schema'".
using System.Reflection;
using CfdWorkbench.Analysis.Notebook;
using CfdWorkbench.Core.Assistant;

static string Const(string name) =>
    (string)typeof(NotebookOrchestrator).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;

// --- E1: the validator, given a valid fixture, with and without a root "schema" key ---
var input = new AssistantValidationInput(AssistantArea.Notebook, AssistantProposalKind.RequirementDecomp);
string valid = """{"kind":"requirement-decomp","foilReq":"foilreq \"1.0\" {\n  brief { discipline: wingfoil-surf; skill: advanced; }\n  rider { mass: 85 kg @stated; }\n  water { kind: salt @defaulted; temp: 15 C @defaulted; }\n}\n","summary":"Parsed brief.","provenance":[{"fieldName":"rider.mass","tag":"Stated","valueDisplay":"85 kg","reason":"User prompt"}]}""";
string withSchema = valid.Replace("{\"kind\"", "{\"schema\":\"requirement-decomp\",\"kind\"");
foreach (var (label, json) in new[] { ("valid", valid), ("valid+schema", withSchema) })
{
    var v = AssistantValidators.ValidateResponse(json, input);
    Console.WriteLine($"E1 {label,-14} verdict={v.Verdict} reason={v.Reason} message={v.Message}");
}

// --- E2: the exact payload the Notebook decomp path sends (same composition as AssistantService.BuildOfflinePreview) ---
string system = "CFD-Workbench AI-Guided Design Notebook — return strict JSON matching the requested schema.";
string directive = Const("TrustedDecompDirective");
var excerpts = new List<UntrustedExcerpt> { new("user-brief", "brief:1", "Design a wingfoil for an 85 kg intermediate rider, max glide.") };
var kr = KnowledgeRetriever.LoadEmbedded();
Console.WriteLine($"E2 knowledge available={kr.Available}");
if (kr.Available)
    foreach (var h in kr.Search("hydrofoil setup brief requirements", 3, AssistantArea.Notebook))
        excerpts.Add(new UntrustedExcerpt("knowledge-snippet", h.Entry.Id, $"{h.Entry.Title}: {h.Entry.Body}"));
var payload = PromptRedactor.RedactPayload(system, directive, excerpts, RedactionContext.Empty);
string wire = payload.CanonicalWirePreview;
Console.WriteLine($"E2 payload bytes={payload.PromptUtf8Bytes}");
foreach (var token in new[] { "\"foilReq\"", "foilReq", "\"provenance\"", "fieldName", "valueDisplay", "\"summary\"", "foilreq \"1.0\"", "allowed fields", "schema" })
    Console.WriteLine($"E2 contains {token,-16} = {wire.Contains(token, StringComparison.Ordinal)}");
Console.WriteLine("---- wire ----");
Console.WriteLine(wire);
