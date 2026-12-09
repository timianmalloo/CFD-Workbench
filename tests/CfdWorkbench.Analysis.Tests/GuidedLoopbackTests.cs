using System.Text;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>W4 step 0 (track D, H9/H10): the shared loopback provider serves pinned replies in order, counts distinct requests,
/// delays a reply on request, and its replay handler refuses a non-loopback host before any socket opens.</summary>
internal static class GuidedLoopbackTests
{
    internal static void Run()
    {
        Check("GuidedLoopback_PinnedRepliesInOrder_CountsAndRecordsRequests_PastEndIs500",
            () => PinnedInOrder().GetAwaiter().GetResult());
        Check("GuidedLoopback_DelayedReply_TimesOutClient_ReplayHandlerRefusesNonLoopbackHost",
            () => DelayAndHostGuard().GetAwaiter().GetResult());
    }

    private static async Task PinnedInOrder()
    {
        using var server = LoopbackServer.Pinned(
            LoopbackReply.AnthropicText("{\"n\":1}"),
            new LoopbackReply(429, "{\"error\":\"rate\"}", Headers: new Dictionary<string, string> { ["retry-after"] = "7" }));
        using var client = new HttpClient(new LoopbackOnlyHandler());
        var first = await client.PostAsync(server.BaseUrl + "/v1/messages", new StringContent("alpha", Encoding.UTF8));
        string firstBody = await first.Content.ReadAsStringAsync();
        var second = await client.PostAsync(server.BaseUrl + "/v1/messages", new StringContent("beta", Encoding.UTF8));
        var third = await client.PostAsync(server.BaseUrl + "/v1/messages", new StringContent("gamma", Encoding.UTF8));

        Equal(200, (int)first.StatusCode, "first status");
        Equal(true, firstBody.Contains("\"text\":\"{\\u0022n\\u0022:1}\"", StringComparison.Ordinal) ||
                    firstBody.Contains("\"text\":\"{\\\"n\\\":1}\"", StringComparison.Ordinal), "first body carries the pinned text: " + firstBody);
        Equal(429, (int)second.StatusCode, "second status");
        Equal("7", second.Headers.TryGetValues("retry-after", out var values) ? values.Single() : null, "retry-after header");
        Equal(500, (int)third.StatusCode, "a request past the last pinned reply");
        Equal(3, server.RequestCount, "request count");
        Equal("alpha|beta|gamma", string.Join("|", server.Requests.Select(r => r.Body)), "recorded bodies in order");
        Equal("0,1,2", string.Join(",", server.Requests.Select(r => r.Index)), "request indexes");
        Equal("/v1/messages", server.Requests[0].Path, "recorded path");
    }

    private static async Task DelayAndHostGuard()
    {
        using var server = LoopbackServer.Pinned(new LoopbackReply(200, "{}", Delay: TimeSpan.FromSeconds(5)));
        using var client = new HttpClient(new LoopbackOnlyHandler()) { Timeout = TimeSpan.FromMilliseconds(300) };
        bool timedOut = false;
        try { await client.GetAsync(server.BaseUrl + "/slow"); }
        catch (TaskCanceledException) { timedOut = true; }
        Equal(true, timedOut, "a delayed reply times the client out");
        Equal(1, server.RequestCount, "the delayed request was received");

        using var guarded = new HttpClient(new LoopbackOnlyHandler());
        string? refusal = null;
        try { await guarded.GetAsync("https://api.anthropic.com/v1/messages"); }
        catch (InvalidOperationException error) { refusal = error.Message; }
        Equal("Loopback replay: a request to non-loopback host 'api.anthropic.com' was refused.", refusal, "non-loopback refusal");
    }
}
