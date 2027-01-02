using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Azure;

// cfdw-node <request.json> <work folder> <out folder> <file with the hash of the bundle> <file with the packages that are newer than the bundle's>: the program of the computer in Azure (docs/architecture/azure-cloud-burst.md).
if (args is not [var request, var work, var results, var bundle, var packages]) return 2;
return await NodeRun.RunAsync(request, work, results, NodeRun.ReadText(bundle).Trim(), NodeRun.Processor(NodeRun.ReadText("/proc/cpuinfo")),
    new LocalCfdRunSubstrate(work, new SystemProcessRunner(), insideLinux: true), TimeProvider.System,
    NodeRun.ReadText(packages).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
