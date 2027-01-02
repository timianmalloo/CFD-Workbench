using BurstProof;
using CfdWorkbench.Azure;
using CfdWorkbench.Core;

// check   <project.cfdw> section|wing <local run id or ->
// prepare <project.cfdw> section|wing <local run id or -> <terms.json> <folder>
// collect <folder> <run id> <local run id or none>
// With `none` in the place of the local run, the first word is a drawing (.foil) or a project whose accepted design is meant, and the point follows at the end:
// speed=7 alpha=3 [water=salt|fresh] [water-temp=15] [refine=1.15] [first-cell-um=1.4] [cl-band=6e-5] [cd-band=1.2e-5] [max-iterations=4000] [watched-winglet=yes]
// The answer is JSON on the standard output. Exit 0: done. 2: not a command. 3: refused, and the answer says why.
static BurstCaseKind? Kind(string word) => word switch { "section" => BurstCaseKind.Section, "wing" => BurstCaseKind.Wing, _ => null };
static string? Run(string word) => word == "-" ? null : word;
try
{
    string answer;
    if (args is ["check", var a, var b, var c, .. var at] && Kind(b) is { } checkKind) answer = Proof.Text(Proof.Check(a, checkKind, Run(c), Proof.PointOf(at)));
    else if (args is ["prepare", var d, var e, var f, var g, var h, .. var point] && Kind(e) is { } sendKind) answer = Proof.Text(await Proof.PrepareAsync(d, sendKind, Run(f), g, h, TimeProvider.System, Proof.PointOf(point)));
    else if (args is ["collect", var i, var j, var k] && Guid.TryParse(j, out var runId)) answer = Proof.Text(await Proof.CollectAsync(i, runId, k, TimeProvider.System));
    else return 2;
    Console.WriteLine(answer);
    return 0;
}
catch (ContractError e)
{
    Console.WriteLine(Proof.Text(new { code = e.Code, message = e.Reason }));
    return 3;
}
