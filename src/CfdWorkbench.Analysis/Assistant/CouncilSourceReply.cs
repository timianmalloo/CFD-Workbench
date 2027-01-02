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

    /// <summary>What three of the four drafts of the first live run got wrong. A mend carries the same rules.</summary>
    internal const string Rules = """
        Three rules that a local check applies to every draft:
        1. A section stands at root, at tip, or at a number with a unit: `at 55 %` of the half span, or a length such as
           `at 230 mm`. A bare number such as 0.55 is refused.
        2. Each section curve (upper and lower) has degree 5, 6 to 32 points and a clamped knot list with 6 more values than
           points. The upper and the lower curve of one section share the knots and the x value of every point.
        3. At the root the first two points of leading, trailing, dihedral, twist and thickness have the same second value.
           The leading and the dihedral curve start at 0.
        """;

    /// <summary>Added to the instruction of the stage when a draft goes back to its own model.</summary>
    internal const string Mend = """
        council-source-mend/1
        Your draft failed the local check. The block of the kind draft is that draft. The block of the kind fault holds
        its first fault: code, line, column, token, the text of that line and the form that is expected. The check stops at its
        first fault, so look through the whole draft for more of the kinds in the three rules.
        Mend the faults and change nothing else in the design. Put the whole mended source in foilDsl. Say in answer, in one or
        two sentences, what you changed.
        """;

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
            profile "Arc middle" {
              upper cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,0.028),(0.21,0.07),(0.59,0.054),(0.88,0.018),(1,0)] ids ["a","b","c","d","e","f"] }
              lower cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,-0.02),(0.21,-0.053),(0.59,-0.037),(0.88,-0.01),(1,0)] ids ["a","b","c","d","e","f"] }
            }
            profile "Arc tip" {
              upper cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,0.025),(0.21,0.064),(0.59,0.049),(0.88,0.016),(1,0)] ids ["a","b","c","d","e","f"] }
              lower cv { degree 5 knots [0,0,0,0,0,0,1,1,1,1,1,1] points [(0,0),(0,-0.021),(0.21,-0.054),(0.59,-0.039),(0.88,-0.012),(1,0)] ids ["a","b","c","d","e","f"] }
            }
          }
          sections { at root profile "Arc" at 55 % profile "Arc middle" at tip profile "Arc tip" }
          tip open
        }
        """;
}
