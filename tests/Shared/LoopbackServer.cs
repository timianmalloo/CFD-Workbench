using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CfdWorkbench.Tests.Shared;

/// <summary>One pinned provider reply: the HTTP status, the body, an optional delay before it is written (a timeout state) and
/// optional headers (for example <c>retry-after</c> on a 429).</summary>
internal sealed record LoopbackReply(int StatusCode, string Body, TimeSpan Delay = default, IReadOnlyDictionary<string, string>? Headers = null)
{
    /// <summary>The origin of a hand-written reply (H6). A recorded reply names its provider, model, date and raw hash instead.</summary>
    public const string AuthoredOrigin = "authored";

    /// <summary>Where the reply came from (H6): <see cref="AuthoredOrigin"/> unless a recorded reply says otherwise. An authored reply
    /// never mints an eval receipt.</summary>
    public string Origin { get; init; } = AuthoredOrigin;

    /// <summary>An Anthropic Messages reply whose single text block is <paramref name="text"/> (the model's JSON answer).</summary>
    public static LoopbackReply AnthropicText(string text, int inputTokens = 100, int outputTokens = 50) =>
        new(200, "{\"id\":\"msg_loopback\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" +
                 System.Text.Json.JsonSerializer.Serialize(text) + "}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":" +
                 inputTokens + ",\"output_tokens\":" + outputTokens + "}}");
}

/// <summary>One request the server received, in arrival order.</summary>
internal sealed record LoopbackRequest(int Index, string Method, string Path, string Body);

/// <summary>
/// A provider stand-in on 127.0.0.1 for the assistant tests of every test project (H9). <see cref="Pinned"/> serves committed
/// replies in order and records each request, so a test can count distinct requests and read what was sent; a request past the
/// last reply gets HTTP 500 and is still counted. <see cref="Start"/> takes a free-form handler. Dispose stops the listener.
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource cts = new();
    private readonly ConcurrentQueue<LoopbackRequest> requests = new();
    private readonly Task loopTask;
    private int count;

    private LoopbackServer(Func<LoopbackServer, HttpListenerContext, int, Task> handler)
    {
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        BaseUrl = $"http://127.0.0.1:{port}";
        listener.Prefixes.Add(BaseUrl + "/");
        listener.Start();
        loopTask = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch (Exception error) when (error is HttpListenerException or ObjectDisposedException or InvalidOperationException) { break; }
                int index = Interlocked.Increment(ref count) - 1;
                _ = Task.Run(async () =>
                {
                    try { await handler(this, ctx, index).ConfigureAwait(false); }
                    catch (Exception error) when (error is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException)
                    {
                        // The client went away (a timeout test cancels mid-delay); there is no one left to answer.
                        try { ctx.Response.Abort(); } catch (ObjectDisposedException) { }
                    }
                });
            }
        });
    }

    /// <summary>The server's origin, for example <c>http://127.0.0.1:51234</c>.</summary>
    public string BaseUrl { get; }

    /// <summary>The number of requests received so far.</summary>
    public int RequestCount => Volatile.Read(ref count);

    /// <summary>The requests <see cref="Pinned"/> recorded, in arrival order.</summary>
    public IReadOnlyList<LoopbackRequest> Requests => requests.OrderBy(r => r.Index).ToArray();

    /// <summary>Serves <paramref name="replies"/> in order, one per request, and records every request body.</summary>
    public static LoopbackServer Pinned(params LoopbackReply[] replies)
    {
        return new LoopbackServer(async (server, ctx, index) =>
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                body = await reader.ReadToEndAsync().ConfigureAwait(false);
            server.requests.Enqueue(new LoopbackRequest(index, ctx.Request.HttpMethod, ctx.Request.Url?.AbsolutePath ?? "", body));
            if (index >= replies.Length)
            {
                await WriteJsonAsync(ctx.Response, 500, "{\"error\":\"loopback: no pinned reply left\"}").ConfigureAwait(false);
                return;
            }
            var reply = replies[index];
            if (reply.Delay > TimeSpan.Zero) await Task.Delay(reply.Delay).ConfigureAwait(false);
            await WriteJsonAsync(ctx.Response, reply.StatusCode, reply.Body, reply.Headers).ConfigureAwait(false);
        });
    }

    /// <summary>Runs <paramref name="handler"/> for every request; the handler reads the request and writes the response itself.</summary>
    public static LoopbackServer Start(Func<HttpListenerContext, Task> handler) => new((_, ctx, _) => handler(ctx));

    /// <summary>Writes a JSON body with <paramref name="statusCode"/> and closes the response.</summary>
    public static async Task WriteJsonAsync(HttpListenerResponse response, int statusCode, string jsonBody,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        if (headers is not null)
            foreach (var (name, value) in headers) response.Headers[name] = value;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        response.Close();
    }

    public void Dispose()
    {
        cts.Cancel();
        try { listener.Stop(); } catch (ObjectDisposedException) { }
        listener.Close();
        try { loopTask.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
        cts.Dispose();
    }
}

/// <summary>
/// An <see cref="HttpMessageHandler"/> that refuses any request whose host is not a loopback address, before any socket opens (H10:
/// pinned replay never reaches the network). Wrap the product's handler with it in a replay run.
/// </summary>
internal sealed class LoopbackOnlyHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    public LoopbackOnlyHandler() : this(new SocketsHttpHandler { AllowAutoRedirect = false }) { }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("Loopback replay: a request with no URI.");
        bool loopback = uri.IsLoopback || (IPAddress.TryParse(uri.Host, out var address) && IPAddress.IsLoopback(address));
        if (!loopback)
            throw new InvalidOperationException($"Loopback replay: a request to non-loopback host '{uri.Host}' was refused.");
        return base.SendAsync(request, cancellationToken);
    }
}
