using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>What a person's act allows: the requests of one run. Only <see cref="SpendConsent.Use"/> makes one.</summary>
public sealed class SpendPermit
{
    internal SpendPermit(Guid runId) => RunId = runId;

    public Guid RunId { get; }
}

/// <summary>What became of a request for a job.</summary>
internal enum JobAnswer { Made, Exists, NoAnswer }

/// <summary>
/// Every request of a burst run. A request that creates or bills needs the permit of that run; a read needs none. An answer that Azure asks to
/// try again, and a read with no answer, is tried three times; the request for a job is sent once and its caller decides.
/// </summary>
public sealed class BurstClient(IAzureTransport transport, IAzureTokenSource tokens, TimeProvider clock)
{
    // Batch and its management: https://learn.microsoft.com/en-us/rest/api/batchservice/jobs/create-job, .../batchmanagement/batch-account/get
    private const string BatchVersion = "?api-version=2026-10-01", AccountVersion = "?api-version=2024-07-01";
    private const int Tries = 3, LargestAnswer = 1 << 20;

    /// <summary>Throws when the Batch account may not start the computer: its quota is read before anything is sent.</summary>
    public async Task CheckQuotaAsync(BurstSetup setup, CancellationToken ct)
    {
        var (status, body) = await ReadAsync(new AzureRequest(AzureService.ResourceManager, "GET",
            $"/subscriptions/{setup.SubscriptionId:D}/resourceGroups/{setup.ResourceGroup}/providers/Microsoft.Batch/batchAccounts/{setup.BatchAccount}" + AccountVersion, AzureEffect.Read), ct).ConfigureAwait(false);
        Expect(status, body, 200);
        using var doc = JsonDocument.Parse(body);
        var account = doc.RootElement.GetProperty("properties");
        int all = account.GetProperty("dedicatedCoreQuota").GetInt32();
        int family = account.TryGetProperty("dedicatedCoreQuotaPerVMFamilyEnforced", out var enforced) && enforced.GetBoolean()
            ? account.GetProperty("dedicatedCoreQuotaPerVMFamily").EnumerateArray()
                .Where(f => string.Equals(f.GetProperty("name").GetString(), setup.VmFamily, StringComparison.OrdinalIgnoreCase)).Select(f => f.GetProperty("coreQuota").GetInt32()).FirstOrDefault()
            : all;
        if (Math.Min(all, family) < setup.Cores)
            throw new ContractError(AzureCodes.Quota, $"Azure has no room for this computer type in your subscription: it needs {setup.Cores} cores, and your limit is {Math.Min(all, family)}. Nothing was sent.");
    }

    /// <summary>The state of a job as Batch names it (<c>active</c>, <c>completed</c>, ...), or null when there is no such job.</summary>
    public async Task<string?> FindJobAsync(string jobId, CancellationToken ct)
    {
        var (status, body) = await ReadAsync(new AzureRequest(AzureService.Batch, "GET", "/jobs/" + jobId + BatchVersion, AzureEffect.Read), ct).ConfigureAwait(false);
        if (status == 404) return null;
        Expect(status, body, 200);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("state").GetString();
    }

    /// <summary>The ids of the jobs in the account that carry our prefix.</summary>
    public async Task<IReadOnlyList<string>> ListJobsAsync(CancellationToken ct)
    {
        var found = new List<string>();
        string? path = "/jobs" + BatchVersion + "&$select=id,state&$filter=startswith(id,'" + BurstLimits.JobPrefix + "')";
        for (int page = 0; path is not null; page++)
        {
            if (page == 100) throw Unexpected(200);
            var (status, body) = await ReadAsync(new AzureRequest(AzureService.Batch, "GET", path, AzureEffect.Read), ct).ConfigureAwait(false);
            Expect(status, body, 200);
            using var doc = JsonDocument.Parse(body);
            found.AddRange(doc.RootElement.GetProperty("value").EnumerateArray()
                .Where(j => !j.TryGetProperty("state", out var state) || state.GetString() != "deleting").Select(j => j.GetProperty("id").GetString()!));
            path = doc.RootElement.TryGetProperty("odata.nextLink", out var next) && next.GetString() is { Length: > 0 } link ? new Uri(link).PathAndQuery : null;
        }
        return found;
    }

    /// <summary>The files of one job in one container.</summary>
    internal async Task<IReadOnlyList<BlobEntry>> ListFilesAsync(string container, string jobId, CancellationToken ct)
    {
        var found = new List<BlobEntry>();
        string marker = "";
        for (int page = 0; page == 0 || marker.Length > 0; page++)
        {
            if (page == 100) throw Unexpected(200);
            var (status, body) = await ReadAsync(new AzureRequest(AzureService.Blob, "GET",
                $"/{container}?restype=container&comp=list&prefix={Uri.EscapeDataString(jobId + "/")}" + (marker.Length > 0 ? "&marker=" + Uri.EscapeDataString(marker) : ""), AzureEffect.Read), ct).ConfigureAwait(false);
            Expect(status, body, 200);
            XElement list;
            try
            {
                using var reader = XmlReader.Create(new MemoryStream(body), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                list = XElement.Load(reader);
            }
            catch (XmlException) { throw Unexpected(status); }
            foreach (var blob in list.Descendants("Blob"))
                found.Add(new BlobEntry(((string?)blob.Element("Name") ?? "")[(jobId.Length + 1)..], (long?)blob.Element("Properties")?.Element("Content-Length") ?? -1,
                    DateTimeOffset.TryParse((string?)blob.Element("Properties")?.Element("Last-Modified"), CultureInfo.InvariantCulture, out var at) ? at : null));
            marker = (string?)list.Element("NextMarker") ?? "";
        }
        return found;
    }

    /// <summary>Deletes the files of one job, each by its exact name from the closed lists. One that is not there is fine.</summary>
    internal async Task DeleteFilesAsync(string jobId, CancellationToken ct)
    {
        foreach (string path in BurstUpload.AllNames.Select(n => $"/{BurstJob.CaseContainer}/{jobId}/{n}").Concat(BurstJob.ResultFiles.Select(n => $"/{BurstJob.OutContainer}/{jobId}/{n}")))
        {
            var (status, body) = await ReadAsync(new AzureRequest(AzureService.Blob, "DELETE", path, AzureEffect.EndsCharge), ct).ConfigureAwait(false);
            if (status != 404) Expect(status, body, 202);
        }
    }

    internal async Task<bool> HasNoFilesAsync(string jobId, CancellationToken ct) =>
        (await ListFilesAsync(BurstJob.CaseContainer, jobId, ct).ConfigureAwait(false)).Count == 0 && (await ListFilesAsync(BurstJob.OutContainer, jobId, ct).ConfigureAwait(false)).Count == 0;

    /// <summary>Deletes a job, which ends it if it still runs. One that is gone or on its way is fine.</summary>
    internal async Task DeleteJobAsync(string jobId, CancellationToken ct)
    {
        var (status, body) = await ReadAsync(new AzureRequest(AzureService.Batch, "DELETE", "/jobs/" + jobId + BatchVersion, AzureEffect.EndsCharge), ct).ConfigureAwait(false);
        if (status != 404 && !(status == 409 && ErrorCode(body) == "JobBeingDeleted")) Expect(status, body, 202);
    }

    /// <summary>True only when the pool was read, has no computer, and is not changing.</summary>
    internal async Task<bool> HasNoComputerAsync(BurstSetup setup, CancellationToken ct)
    {
        var (status, body) = await ReadAsync(new AzureRequest(AzureService.Batch, "GET", "/pools/" + setup.PoolId + BatchVersion, AzureEffect.Read), ct).ConfigureAwait(false);
        if (status == 404) return true;
        Expect(status, body, 200);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("currentDedicatedNodes").GetInt32() == 0 && doc.RootElement.GetProperty("allocationState").GetString() == "steady";
    }

    /// <summary>Writes one result file to <paramref name="to"/> as it arrives and gives its SHA-256, or null when it is not there. More bytes than <paramref name="most"/> are never written.</summary>
    internal async Task<string?> GetResultFileAsync(string jobId, string name, Stream to, long most, CancellationToken ct)
    {
        var request = new AzureRequest(AzureService.Blob, "GET", $"/{BurstJob.OutContainer}/{jobId}/{name}", AzureEffect.Read);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                var token = await tokens.GetAsync(request.Service, ct).ConfigureAwait(false);
                using var response = await transport.SendAsync(request, token, ct).ConfigureAwait(false);
                if (response.Status == 404) return null;
                if (!Again(response.Status))
                {
                    Expect(response.Status, [], 200);
                    to.SetLength(0);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    byte[] piece = new byte[1 << 16];
                    long all = 0;
                    while (true)
                    {
                        int read;
                        try { read = await response.Body.ReadAsync(piece, ct).ConfigureAwait(false); }
                        catch (IOException) { throw new AzureNoAnswerException(); }   // the connection was cut: from the start again
                        if (read == 0) return Convert.ToHexStringLower(hash.GetHashAndReset());
                        if ((all += read) > most) throw new ContractError(AzureCodes.BundleHash, "A result file is longer than its list says, so it was not stored. The file in Azure stays. Collect again.");
                        hash.AppendData(piece, 0, read);
                        await to.WriteAsync(piece.AsMemory(0, read), ct).ConfigureAwait(false);
                    }
                }
            }
            catch (AzureNoAnswerException) { }
            if (attempt == Tries) throw NoAnswer();
            await PauseAsync(attempt, ct).ConfigureAwait(false);
        }
    }

    internal async Task PutCaseFileAsync(SpendPermit permit, string name, byte[] bytes, CancellationToken ct)
    {
        var (status, body) = await ReadAsync(new AzureRequest(AzureService.Blob, "PUT", $"/{BurstJob.CaseContainer}/{BurstPlan.JobIdOf(permit.RunId)}/{name}", AzureEffect.Creates, bytes), ct).ConfigureAwait(false);
        Expect(status, body, 201);
    }

    /// <summary>Sends the request for the job once. A refusal throws; an answer that says nothing about the effect is <see cref="JobAnswer.NoAnswer"/>.</summary>
    internal async Task<JobAnswer> CreateJobAsync(SpendPermit permit, BurstSetup setup, BurstPlan plan, CancellationToken ct)
    {
        if (permit.RunId != plan.RunId) throw new InvalidOperationException("The permit is of another run.");
        try
        {
            var (status, body) = await SendAsync(new AzureRequest(AzureService.Batch, "POST", "/jobs" + BatchVersion, AzureEffect.Creates, BurstJob.Body(setup, plan)), ct).ConfigureAwait(false);
            if (status == 409 && ErrorCode(body) == "JobExists") return JobAnswer.Exists;
            if (Again(status)) return JobAnswer.NoAnswer;
            Expect(status, body, 201);
            return JobAnswer.Made;
        }
        catch (AzureNoAnswerException) { return JobAnswer.NoAnswer; }
    }

    internal Task PauseAsync(int attempt, CancellationToken ct) => Task.Delay(TimeSpan.FromSeconds(1 << attempt), clock, ct);

    /// <summary>For a request that may be repeated without harm: a read, and a file written whole under its own name.</summary>
    private async Task<(int Status, byte[] Body)> ReadAsync(AzureRequest request, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                var answer = await SendAsync(request, ct).ConfigureAwait(false);
                if (!Again(answer.Status) || attempt == Tries) return answer;
            }
            catch (AzureNoAnswerException) when (attempt < Tries) { }
            catch (AzureNoAnswerException) { throw NoAnswer(); }
            await PauseAsync(attempt, ct).ConfigureAwait(false);
        }
    }

    private async Task<(int Status, byte[] Body)> SendAsync(AzureRequest request, CancellationToken ct)
    {
        var token = await tokens.GetAsync(request.Service, ct).ConfigureAwait(false);
        using var response = await transport.SendAsync(request, token, ct).ConfigureAwait(false);
        using var copy = new MemoryStream();
        byte[] piece = new byte[8192];
        try
        {
            int read;
            while ((read = await response.Body.ReadAsync(piece, ct).ConfigureAwait(false)) > 0)
            {
                if (copy.Length + read > LargestAnswer) throw Unexpected(response.Status);
                copy.Write(piece, 0, read);
            }
        }
        catch (IOException) { throw new AzureNoAnswerException(); }
        return (response.Status, copy.ToArray());
    }

    private static bool Again(int status) => status is 408 or 429 or >= 500;

    private static void Expect(int status, byte[] body, int expected)
    {
        if (status == expected) return;
        throw status switch
        {
            401 => new ContractError(AzureCodes.SignIn, "You are signed out of Azure. Sign in again."),
            403 => new ContractError(AzureCodes.Rights, "Your account may not do this. It needs the daily roles of the burst setup."),
            409 when ErrorCode(body) == "ActiveJobAndScheduleQuotaReached" => new ContractError(AzureCodes.Quota, "Azure takes no more jobs in this Batch account now."),
            _ when Again(status) => NoAnswer(),
            _ => Unexpected(status)
        };
    }

    private static ContractError NoAnswer() => new(AzureCodes.NoAnswer, "Azure does not answer now. What this computer knows of the run is kept, and it looks again at the next start.");

    private static ContractError Unexpected(int status) => new(AzureCodes.Unexpected, $"Azure gave an answer that this app does not know (HTTP {status}).");

    /// <summary>The fixed code of a Batch error, or null. Its message is never shown or kept: it can name the account.</summary>
    private static string? ErrorCode(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }
}
