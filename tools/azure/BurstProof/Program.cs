using BurstProof;
using CfdWorkbench.Azure;
using CfdWorkbench.Core;

// check   <project.cfdw> section|wing <local run id or ->
// prepare <project.cfdw> section|wing <local run id or -> <terms.json> <folder>
// collect <folder> <run id> <local run id>
// The answer is JSON on the standard output. Exit 0: done. 2: not a command. 3: refused, and the answer says why.
static BurstCaseKind? Kind(string word) => word switch { "section" => BurstCaseKind.Section, "wing" => BurstCaseKind.Wing, _ => null };
static string? Run(string word) => word == "-" ? null : word;
try
{
    string answer;
    if (args is ["check", var a, var b, var c] && Kind(b) is { } checkKind) answer = Proof.Text(Proof.Check(a, checkKind, Run(c)));
    else if (args is ["prepare", var d, var e, var f, var g, var h] && Kind(e) is { } sendKind) answer = Proof.Text(await Proof.PrepareAsync(d, sendKind, Run(f), g, h, TimeProvider.System));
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
