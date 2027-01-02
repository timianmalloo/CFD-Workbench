using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;

namespace CfdWorkbench.Azure;

/// <summary>The one request that makes the job and its only task, and the file that tells the node what to do. Text is constant; data travels in files.</summary>
public static class BurstJob
{
    public const string CaseContainer = "case", OutContainer = "out", ImageContainer = "image", RequestFile = "request.json", TaskId = "run", NodeIdentity = "cfdw-node";

    /// <summary>
    /// What the task runs. As root it only checks and installs: the manifest of the bundle against the digest that the setup put on the node, then
    /// each file against the manifest, and only then it runs the bundle's own install, which proves that the set is whole. The node program runs as a user of its own with no way back
    /// and nothing of the task's environment, in a folder made here, so it does not need to reach the folders of Batch. Root then takes its plain files back.
    /// </summary>
    public const string CommandLine = "/bin/sh -c '"
        + "set -eu; cd \"$AZ_BATCH_TASK_WORKING_DIR\"; want=/etc/cfdw/bundle.sha256; n=0; "
        + "while [ ! -s \"$want\" ]; do n=$((n+1)); [ \"$n\" -le 120 ] || exit 71; sleep 1; done; "
        + "[ \"$(sha256sum bundle/manifest.sha256 | cut -c1-64)\" = \"$(cat \"$want\")\" ] || exit 72; "
        + "( cd bundle && sha256sum --check --strict --quiet manifest.sha256 ) || exit 72; "
        + "sh bundle/install.sh bundle /etc/cfdw/packages || exit $?; "   // tools/azure/install.sh: it ends with 74 when a package of the bundle is missing
        + "id cfdw >/dev/null 2>&1 || useradd --system --user-group --shell /usr/sbin/nologin cfdw; "
        + "w=/mnt/cfdw; rm -rf \"$w\"; install -d -m 755 \"$w\"; cp -r bundle/node \"$w/node\"; cp -r \"$AZ_BATCH_JOB_ID\" \"$w/case\"; "
        + "chmod -R a+rX \"$w\"; chmod a+x \"$w/node/cfdw-node\"; install -d -o cfdw -g cfdw \"$w/work\" \"$w/out\"; cd \"$w/work\"; rc=0; "
        + "setpriv --reuid=cfdw --regid=cfdw --clear-groups --no-new-privs --bounding-set=-all /usr/bin/env -i PATH=/usr/bin:/bin "
        + "\"$w/node/cfdw-node\" \"$w/case/" + RequestFile + "\" \"$w/work\" \"$w/out\" \"$want\" /etc/cfdw/packages || rc=$?; "
        + "cd \"$AZ_BATCH_TASK_WORKING_DIR\"; install -d out; find \"$w/out\" -maxdepth 1 -type f -exec cp -t out {} +; exit $rc'";

    /// <summary>The files that a run returns, by the fixed names that the node gives them. Nothing else is uploaded and nothing else is asked for.</summary>
    public static IReadOnlyList<string> ResultFiles { get; } =
    [
        "result.json", "mesh-points.gz", "mesh-faces.gz", "mesh-owner.gz", "mesh-neighbour.gz", "mesh-boundary.gz", "cellDeterminant.gz", "U.gz", "p.gz", "nuTilda.gz",
        "k.gz", "omega.gz", "forceCoeffs.gz", "solverInfo.gz", "yPlus.gz", "wingYPlus.gz", "wallShearStress.gz", "wingPressure.gz", "wingShear.gz", "log-mesh.gz", "log-checkMesh.gz",
        "log-solve.gz", "log-decompose.gz", "log-reconstruct.gz"
    ];

    /// <summary>The closed text of <c>request.json</c>: the run, its absolute end, and each file with its size and SHA-256.</summary>
    public static byte[] Request(BurstPlan plan, DateTimeOffset deadlineUtc, BurstUpload upload) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 1,
        runId = plan.RunId,
        runKey = plan.RunKey,
        kind = plan.Kind == BurstCaseKind.Wing ? "wing" : "section",
        solver = plan.Solver,
        solverVersion = plan.SolverVersion,
        deadlineUtc = deadlineUtc.UtcDateTime,
        leastWorkMinutes = (int)BurstLimits.LeastWork(plan.Kind).TotalMinutes,
        files = upload.Files.Select(f => new { name = f.Name, bytes = f.Bytes.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(f.Bytes)) })
    });

    /// <summary>The body of the one request that makes the job. It starts nothing by itself: to send it from the app takes a permit.</summary>
    public static byte[] Body(BurstSetup setup, BurstPlan plan)
    {
        string Container(string name) => "https://" + setup.StorageAccount + ".blob.core.windows.net/" + name;
        var identity = new
        {
            resourceId = $"/subscriptions/{setup.SubscriptionId:D}/resourceGroups/{setup.ResourceGroup}/providers/Microsoft.ManagedIdentity/userAssignedIdentities/{NodeIdentity}"
        };
        object From(string container, string prefix) => new { storageContainerUrl = Container(container), blobPrefix = prefix, identityReference = identity };
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            id = plan.JobId,
            poolInfo = new { poolId = setup.PoolId },
            constraints = new { maxWallClockTime = XmlConvert.ToString(plan.TimeLimit), maxTaskRetryCount = 0 },
            jobManagerTask = new
            {
                id = TaskId,
                commandLine = CommandLine,
                killJobOnCompletion = true,
                runExclusive = true,
                allowLowPriorityNode = false,
                userIdentity = new { autoUser = new { scope = "task", elevationLevel = "admin" } },
                constraints = new { maxTaskRetryCount = 0 },
                resourceFiles = new[] { From(ImageContainer, "bundle/"), From(CaseContainer, plan.JobId + "/") },
                outputFiles = ResultFiles.Select(name => new
                {
                    filePattern = "out/" + name,
                    destination = new { container = new { containerUrl = Container(OutContainer), path = plan.JobId + "/" + name, identityReference = identity } },
                    uploadOptions = new { uploadCondition = "taskcompletion" }
                })
            }
        });
    }
}
