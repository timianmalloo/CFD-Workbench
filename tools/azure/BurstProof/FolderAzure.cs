using System.Net;
using System.Text;
using System.Xml.Linq;
using CfdWorkbench.Azure;

namespace BurstProof;

/// <summary>
/// Azure as it is after burst_run.py brought the files of an ended run here and deleted the rest: the files of one folder, no job and no computer. It
/// opens no connection. A delete is only noted: the folder stays, so a collect can be done again.
/// </summary>
internal sealed class FolderAzure(string folder) : IAzureTransport, IAzureTokenSource
{
    private readonly HashSet<string> deleted = new(StringComparer.Ordinal);

    public ValueTask<AzureToken> GetAsync(AzureService service, CancellationToken ct) => ValueTask.FromResult(new AzureToken("", DateTimeOffset.MaxValue));

    public Task<AzureResponse> SendAsync(AzureRequest request, AzureToken token, CancellationToken ct)
    {
        string[] parts = request.Path.Split('?')[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        AzureResponse answer = (request.Service, request.Method, parts) switch
        {
            (AzureService.Batch, "GET" or "DELETE", ["jobs" or "pools", _]) => Of(404),
            (AzureService.Blob, "GET", [var container]) => Of(200, List(container, Uri.UnescapeDataString(request.Path.Split("prefix=")[1].Split('&')[0]))),
            (AzureService.Blob, "GET", [BurstJob.OutContainer, _, var name]) when Has(name) => new AzureResponse(200, new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)),
            (AzureService.Blob, "GET", _) => Of(404),
            (AzureService.Blob, "DELETE", [BurstJob.OutContainer, _, var name]) => Of(deleted.Add(name) && File.Exists(Path.Combine(folder, name)) ? 202 : 404),
            (AzureService.Blob, "DELETE", _) => Of(404),
            _ => throw new InvalidOperationException("The proof tool reads a folder. It sends nothing: " + request.Method + " " + request.Service)
        };
        return Task.FromResult(answer);
    }

    private bool Has(string name) => BurstJob.ResultFiles.Contains(name, StringComparer.Ordinal) && !deleted.Contains(name) && File.Exists(Path.Combine(folder, name));

    private string List(string container, string prefix) => new XElement("EnumerationResults", new XElement("Blobs",
        (container == BurstJob.OutContainer ? BurstJob.ResultFiles.Where(Has) : []).Select(n => new XElement("Blob", new XElement("Name", prefix + n),
            new XElement("Properties", new XElement("Content-Length", new FileInfo(Path.Combine(folder, n)).Length), new XElement("Last-Modified", File.GetLastWriteTimeUtc(Path.Combine(folder, n)).ToString("R")))))),
        new XElement("NextMarker")).ToString();

    private static AzureResponse Of(int status, string body = "") => new((int)(HttpStatusCode)status, new MemoryStream(Encoding.UTF8.GetBytes(body)));
}
