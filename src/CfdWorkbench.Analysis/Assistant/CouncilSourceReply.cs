using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Analysis.Assistant;

/// <summary>Untrusted commentary and inert declarative source. This envelope has no action or score field.</summary>
internal sealed record CouncilSourceReply(string Stage, string PacketBlake3, string Challenge, string Answer, string FoilDsl)
{
    internal const string Schema = """
        {"type":"object","additionalProperties":false,"required":["stage","packetBlake3","challenge","answer","foilDsl"],
         "properties":{"stage":{"type":"string"},"packetBlake3":{"type":"string"},"challenge":{"type":"string"},
         "answer":{"type":"string"},"foilDsl":{"type":"string"}}}
        """;

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 2,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static CouncilSourceReply? Read(string raw, AssistantValidationInput input, string challenge, string? key)
    {
        CouncilSourceReply? reply;
        try { reply = JsonSerializer.Deserialize<CouncilSourceReply>(raw, Wire); }
        catch (JsonException) { return null; }

        if (reply == null || reply.Stage != input.CouncilStage || reply.PacketBlake3 != input.PacketBlake3 ||
            reply.Challenge != challenge || string.IsNullOrWhiteSpace(reply.Answer) ||
            reply.Stage is not ("open" or "collaborate" or "disconfirm" or "converge") ||
            reply.Stage is "disconfirm" or "converge" && reply.FoilDsl.Length != 0) return null;

        // Never treat privacy-edited source as the bytes the model proposed.
        var context = RedactionContext.Empty with { ActiveApiKey = key };
        string Redact(string text) => PromptRedactor.RedactCouncilPayload("", text, [], context).UserPrompt;
        return Redact(reply.FoilDsl) != reply.FoilDsl
            ? reply with { Answer = Redact(reply.Answer), FoilDsl = "", SourceWithheld = true }
            : reply with { Answer = Redact(reply.Answer) };
    }

    [JsonIgnore]
    internal bool SourceWithheld { get; private init; }

    // A checked syntax example, never a candidate menu or a constraint on future grammar.
    internal const string Example = """
        foildsl "4.3"
        foil "Arc" {
          units mm
          half_span 470 mm
          evaluator "cfdw-cv" "2"
          symmetry mirror_y
          planform {
            leading cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.31,0),(0.69,-7),(1,0)] ids ["a", "b", "c", "d"] }
            trailing cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,125),(0.28,125),(0.74,78),(1,25)] ids ["a", "b", "c", "d"] }
            corners { leading 4 trailing 2 }
          }
          dihedral cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.3,0),(0.7,-7),(1,9)] ids ["a", "b", "c", "d"] }
          twist cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0),(0.3,0),(0.7,-1),(1,-5)] ids ["a", "b", "c", "d"] }
          thickness cv { degree 3 knots [0,0,0,0,1,1,1,1] points [(0,0.11),(0.3,0.11),(0.7,0.1),(1,0.08)] ids ["a", "b", "c", "d"] }
          profiles {
            profile "Arc" {
              upper cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,0.03),(0.21,0.074),(0.59,0.058),(0.88,0.02),(1,0)] ids ["a","b","c","d","e","f"] }
              lower cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,-0.02),(0.21,-0.055),(0.59,-0.038),(0.88,-0.01),(1,0)] ids ["a","b","c","d","e","f"] }
            }
          }
          sections { at root profile "Arc" at tip profile "Arc" }
          tip open
        }
        """;
}
