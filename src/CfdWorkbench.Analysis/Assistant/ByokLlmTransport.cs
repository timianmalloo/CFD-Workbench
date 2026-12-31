using System.Buffers;
using System.Security.Cryptography;
using CfdWorkbench.Core;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Analysis.Assistant;

public enum AssistantTransportErrorKind
{
    None,
    InvalidEndpoint,
    RedirectRefused,
    AuthenticationFailed,
    RateLimitedOrQuota,
    QuotaExhausted,
    Timeout,
    NetworkUnavailable,
    ResponseTooLarge,
    RequestTooLarge,
    ProviderError,
    MalformedResponse,
    IncompleteResponse
}

public sealed record EndpointValidationResult(
    bool IsValid,
    string? CanonicalOrigin,
    Uri? BaseUri,
    string? ErrorCode,
    string? Message);

public sealed record LlmTransportRequest(
    AssistantProviderKind ProviderKind,
    string EndpointUrl,
    string ModelId,
    string ApiKey,
    RedactedPromptPayload Payload,
    int PerRequestMaxTokens,
    int TimeoutSeconds,
    string? ResponseJsonSchema = null,
    bool? PreferStreaming = null,
    Action<LlmStreamProgress>? OnStreamProgress = null);

public sealed record LlmTransportResponse(
    bool Succeeded,
    string? RawText,
    int? UsageInputTokens,
    int? UsageOutputTokens,
    long DurationMs,
    int? HttpStatusCode,
    AssistantTransportErrorKind ErrorKind,
    string? ErrorCode,
    string? ErrorMessage,
    int? RetryAfterSeconds = null,
    int? UsageThoughtsTokens = null,
    string? PayloadSha256 = null,
    string? ProviderErrorCode = null)
{
    /// <summary>An error that the provider reported inside the stream, after HTTP 200, and that a second try can outlive.</summary>
    public bool Temporary { get; init; }
    /// <summary>The provider's own word for why the reply ended; null when it gave none.</summary>
    public string? StopReason { get; init; }
    /// <summary>The usage came with the end of the reply. A count that a provider gives earlier is not the cost, and it never leaves the transport.</summary>
    public bool UsageIsFinal { get; init; }
    /// <summary>Milliseconds to the first event of a streamed reply and to its first text.</summary>
    public long? FirstEventMs { get; init; }
    public long? FirstTextMs { get; init; }
}

/// <summary>
/// Zero-new-NuGet <c>.NET 10</c> BCL <see cref="HttpClient"/> BYOK LLM wire transport
/// (docs/design/byok-assistants.md §3.3, C2). Supports Anthropic <c>/v1/messages</c> and OpenAI-compatible
/// <c>/v1/chat/completions</c>, disables HTTP redirects (<c>AllowAutoRedirect = false</c>), keeps default OS TLS
/// certificate validation, enforces strict HTTPS / exact loopback endpoint validation, bounds responses at 1 MiB,
/// and defensively scrubs active keys from all error messages.
/// </summary>
public sealed class ByokLlmTransport : IDisposable
{
    public const int MaxResponseBytes = 1_048_576;
    /// <summary>The whole stream. A reply of 500,000 tokens (the largest context without an output maximum) in events of 500 bytes
    /// each fits; the text that is kept stays under <see cref="MaxResponseBytes"/>.</summary>
    public const int MaxSseStreamBytes = 256 * 1024 * 1024;
    /// <summary>One line of the stream, which the reader must hold in memory.</summary>
    public const int MaxSseLineBytes = 8 * 1024 * 1024;
    public const string AnthropicApiVersion = "2023-06-01";
    private const int MaxErrorSnippetChars = 240;

    private static readonly Regex HeaderSecretRegex = new(
        @"(?i)(?:x-goog-api-key|x-api-key|authorization)[""']?\s*[:=]\s*[""']?(?:bearer\s+)?[^\s,;""']+",
        RegexOptions.CultureInvariant);

    private readonly HttpClient httpClient;
    private readonly bool ownsClient;

    public ByokLlmTransport()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            // PostAsync pins HTTP/1.1 (RequestVersionExact), where HTTP/2 PING frames do not run; configure OS TCP keep-alive
            // probes (30 s idle, 10 s interval, 3 retries) so NAT/firewalls do not drop 125 s non-streaming reasoning calls.
            ConnectCallback = static async (context, cancellationToken) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                    socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
                    socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);
                    socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
                    await socket.ConnectAsync(context.DnsEndPoint, cancellationToken).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
            // SslOptions.RemoteCertificateValidationCallback intentionally left null (default OS TLS validation).
        };
        httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        ownsClient = true;
    }

    internal ByokLlmTransport(HttpMessageHandler customHandler, bool disposeHandler = false)
    {
        ArgumentNullException.ThrowIfNull(customHandler);
        httpClient = new HttpClient(customHandler, disposeHandler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        ownsClient = true;
    }

    public static EndpointValidationResult ValidateEndpointUri(string? endpointUrl)
    {
        if (string.IsNullOrWhiteSpace(endpointUrl))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-EMPTY",
                "Endpoint refused: enter a single HTTPS endpoint (or exact localhost / 127.0.0.1 / ::1).");
        }

        string trimmed = endpointUrl.Trim();
        foreach (char c in trimmed)
        {
            if (char.IsWhiteSpace(c) || c < 0x20 || c == 0x7F)
            {
                return new EndpointValidationResult(
                    false, null, null, "ASSISTANT-ENDPOINT-INVALID",
                    "Endpoint refused: URL contains whitespace or control characters.");
            }
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-INVALID",
                "Endpoint refused: invalid absolute URL.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-USERINFO",
                "Endpoint refused: userinfo@ credentials in the endpoint URL are not allowed.");
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-QUERY",
                "Endpoint refused: query strings and fragments are not allowed on the configured endpoint.");
        }

        // Advisory #2: use DnsSafeHost so IPv6 literals like http://[::1]:8080 yield "::1" for IPAddress.TryParse.
        string dnsHost = uri.DnsSafeHost;
        if (string.IsNullOrWhiteSpace(dnsHost))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-HOST",
                "Endpoint refused: missing host.");
        }

        bool parsedIp = IPAddress.TryParse(dnsHost, out var ipAddress);
        if (parsedIp && (ipAddress!.Equals(IPAddress.Any) || ipAddress.Equals(IPAddress.IPv6Any)))
        {
            return new EndpointValidationResult(
                false, null, null, "ASSISTANT-ENDPOINT-HOST",
                "Endpoint refused: wildcard bind address (0.0.0.0 / ::) is not allowed.");
        }

        bool isExactLoopback =
            string.Equals(dnsHost, "localhost", StringComparison.OrdinalIgnoreCase) ||
            (parsedIp && IPAddress.IsLoopback(ipAddress!));

        bool isHttps = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        bool isHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttps && !(isHttp && isExactLoopback))
        {
            return new EndpointValidationResult(
                false, null, null, isHttp ? "ASSISTANT-ENDPOINT-INSECURE" : "ASSISTANT-ENDPOINT-SCHEME",
                "Endpoint refused: use HTTPS (or exact localhost / 127.0.0.1 / ::1) with no userinfo or lookalike host.");
        }

        string canonicalOrigin = AssistantEvalSuite.CanonicalizeEndpointOrigin(trimmed);
        return new EndpointValidationResult(true, canonicalOrigin, uri, null, null);
    }

    public static string ScrubSecrets(string? text, string? activeApiKey)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        var additional = new List<string>();
        if (!string.IsNullOrEmpty(activeApiKey))
        {
            additional.Add(Uri.EscapeDataString(activeApiKey));
            additional.Add(WebUtility.UrlEncode(activeApiKey));
            additional.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(activeApiKey)));
            foreach (var token in additional.Append(activeApiKey).OrderByDescending(s => s.Length))
                text = text.Replace(token, "[REDACTED_SECRET]", StringComparison.Ordinal);
        }

        var ctx = new RedactionContext(activeApiKey, additional, [], [], []);
        (string scrubbed, _) = PromptRedactor.ScrubSecrets(text, ctx);
        scrubbed = HeaderSecretRegex.Replace(scrubbed, "[REDACTED_SECRET]");
        return scrubbed;
    }

    public Task<LlmTransportResponse> SendAsync(LlmTransportRequest request, CancellationToken ct = default) =>
        SendAsync(request, null, ct);

    internal async Task<LlmTransportResponse> SendAsync(LlmTransportRequest request,
        Func<string, int, CancellationToken, Task<bool>>? reserve, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Payload);

        var sw = Stopwatch.StartNew();

        if (!Enum.IsDefined(request.ProviderKind))
            return Error(sw, null, AssistantTransportErrorKind.InvalidEndpoint, AssistantSettings.UnknownProviderCode, "Unknown provider.");
        bool gemini = request.ProviderKind == AssistantProviderKind.GoogleGemini;
        if (gemini && !FrontierModelId.ValidGeminiSegment(request.ModelId))
            return Error(sw, null, AssistantTransportErrorKind.InvalidEndpoint, "ASSISTANT-MODEL-ID-INVALID", "Invalid Gemini model id.");
        var endpoint = ValidateEndpointUri(request.EndpointUrl);
        if (!endpoint.IsValid || endpoint.BaseUri is null)
        {
            return Error(
                sw,
                null,
                AssistantTransportErrorKind.InvalidEndpoint,
                endpoint.ErrorCode ?? "ASSISTANT-ENDPOINT-INVALID",
                endpoint.Message ?? "Invalid endpoint.");
        }

        if (gemini && endpoint.BaseUri.AbsolutePath != "/")
            return Error(sw, null, AssistantTransportErrorKind.InvalidEndpoint, "ASSISTANT-ENDPOINT-PATH", "Gemini requires an origin.");
        string trimmedApiKey = (request.ApiKey ?? "").Trim();
        if (trimmedApiKey.Length == 0 || trimmedApiKey.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return Error(sw, null, AssistantTransportErrorKind.AuthenticationFailed, "ASSISTANT-NO-KEY", "No API key configured.");
        }
        if (!string.Equals(trimmedApiKey, request.ApiKey, StringComparison.Ordinal))
            request = request with { ApiKey = trimmedApiKey };

        if (string.IsNullOrWhiteSpace(request.ModelId))
        {
            return Error(sw, null, AssistantTransportErrorKind.InvalidEndpoint, "ASSISTANT-MODEL", "Model identifier is required.");
        }

        bool isExactLoopback =
            string.Equals(endpoint.BaseUri.DnsSafeHost, "localhost", StringComparison.OrdinalIgnoreCase) ||
            (IPAddress.TryParse(endpoint.BaseUri.DnsSafeHost, out var epIp) && IPAddress.IsLoopback(epIp));
        bool useStreaming = request.PreferStreaming ?? (ownsClient && !isExactLoopback);

        Uri targetUri = BuildTargetUri(endpoint.BaseUri, request.ProviderKind, request.ModelId, useStreaming);
        bool useOpenAiResponses = request.ProviderKind == AssistantProviderKind.OpenAiCompatible &&
            UsesOpenAiResponsesApi(endpoint.BaseUri);
        byte[] bodyBytes = BuildRequestBody(request, useOpenAiResponses, useStreaming);
        string hash = Convert.ToHexStringLower(SHA256.HashData(bodyBytes));
        if (reserve != null && !await reserve(hash, bodyBytes.Length, ct).ConfigureAwait(false))
            return Error(sw, null, AssistantTransportErrorKind.ProviderError, "ASSISTANT-DAILY-CAP", "Request credit unavailable.");
        var result = await PostAsync(request, targetUri, bodyBytes, useStreaming, isExactLoopback, sw, ct).ConfigureAwait(false);
        // The one door for every text of a provider that is stored or shown: a provider can echo the credential anywhere.
        return result with
        {
            PayloadSha256 = hash,
            UsageInputTokens = result.UsageIsFinal ? result.UsageInputTokens : null,
            UsageOutputTokens = result.UsageIsFinal ? result.UsageOutputTokens : null,
            UsageThoughtsTokens = result.UsageIsFinal ? result.UsageThoughtsTokens : null,
            StopReason = result.StopReason is { } reason ? KnownStopReasons.Contains(reason) ? reason : "other" : null,
            ProviderErrorCode = result.ProviderErrorCode is { } code ? ScrubSecrets(code, request.ApiKey) : null,
            ErrorMessage = result.ErrorMessage is { } message ? ScrubSecrets(message, request.ApiKey) : null
        };
    }

    private async Task<LlmTransportResponse> PostAsync(LlmTransportRequest request, Uri targetUri, byte[] bodyBytes,
        bool useStreaming, bool isExactLoopback, Stopwatch sw, CancellationToken ct)
    {
        using var httpReq = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Version = HttpVersion.Version11, VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        httpReq.Headers.ExpectContinue = false;
        if (useStreaming)
            httpReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        httpReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        switch (request.ProviderKind)
        {
            case AssistantProviderKind.Anthropic:
                httpReq.Headers.Add("x-api-key", request.ApiKey);
                httpReq.Headers.Add("anthropic-version", AnthropicApiVersion);
                break;
            case AssistantProviderKind.OpenAiCompatible:
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey);
                break;
            case AssistantProviderKind.XaiGrok:
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey);
                break;
            case AssistantProviderKind.GoogleGemini:
                httpReq.Headers.Add("x-goog-api-key", request.ApiKey);
                break;
            default: throw new ContractError(AssistantSettings.UnknownProviderCode);
        }

        httpReq.Content = new ByteArrayContent(bodyBytes);
        httpReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

        int timeoutSec = EffectiveTimeoutSeconds(request.TimeoutSeconds);
        // Live remote HTTPS SSE streams run without an arbitrary wall-clock cutoff while the socket/stream stays alive
        // (ConnectTimeout + OS TCP keep-alive detect dead connections; user cancels manually via ct).
        bool enforceWallClockTimeout = timeoutSec > 0 && !(useStreaming && !isExactLoopback);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (enforceWallClockTimeout)
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

        ReportStreamProgress(request, LlmStreamPhase.Connecting, sw, 0, 0, 0);

        try
        {
            using var response = await httpClient
                .SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            int statusCode = (int)response.StatusCode;

            // C2: 3xx redirect refusal — AllowAutoRedirect = false guarantees the API key is never forwarded.
            if (statusCode is >= 300 and <= 399)
            {
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.RedirectRefused,
                    "ASSISTANT-REDIRECT-REFUSED",
                    Labels.AssistantRedirectRefused);
            }

            string? mediaType = response.Content.Headers.ContentType?.MediaType;
            bool isSseResponse = statusCode is >= 200 and < 300 &&
                string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase);

            if (isSseResponse)
            {
                ReportStreamProgress(request, LlmStreamPhase.Connected, sw, 0, 0, 0);
                var course = new StreamCourse();
                return await ReadAndParseSseAsync(request, response.Content, statusCode, sw, course, timeoutCts.Token).ConfigureAwait(false) with
                    { UsageIsFinal = course.FinalUsage, StopReason = course.StopReason, FirstEventMs = course.FirstEventMs, FirstTextMs = course.FirstTextMs };
            }

            if (response.Content.Headers.ContentLength is { } contentLen && contentLen > MaxResponseBytes)
            {
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.ResponseTooLarge,
                    "ASSISTANT-RESPONSE-TOO-LARGE",
                    $"Provider response exceeded the {MaxResponseBytes} byte limit.");
            }

            var (bodyOk, responseText) = await ReadBoundedUtf8Async(response.Content, MaxResponseBytes, timeoutCts.Token).ConfigureAwait(false);
            if (!bodyOk)
            {
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.ResponseTooLarge,
                    "ASSISTANT-RESPONSE-TOO-LARGE",
                    $"Provider response exceeded the {MaxResponseBytes} byte limit.");
            }

            if (statusCode is 401 or 403 || statusCode == 400 &&
                (request.ProviderKind == AssistantProviderKind.GoogleGemini && InvalidGoogleKey(responseText) ||
                 request.ProviderKind == AssistantProviderKind.XaiGrok && InvalidXaiKey(responseText)))
            {
                string snippet = ScrubAndBoundSnippet(responseText, request.ApiKey);
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.AuthenticationFailed,
                    "ASSISTANT-AUTH-FAILED",
                    $"Authentication failed (HTTP {statusCode}): {snippet}");
            }

            if (statusCode == 402 || statusCode == 429 && IsQuotaExhausted(responseText))
            {
                string snippet = ScrubAndBoundSnippet(responseText, request.ApiKey);
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.QuotaExhausted,
                    "ASSISTANT-QUOTA-EXHAUSTED",
                    $"API credit balance or billing quota exhausted (HTTP {statusCode}): {snippet}");
            }

            if (statusCode == 429)
            {
                string snippet = ScrubAndBoundSnippet(responseText, request.ApiKey);
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.RateLimitedOrQuota,
                    "ASSISTANT-RATE-LIMITED",
                    $"Rate limit or quota exceeded (HTTP 429): {snippet}") with { RetryAfterSeconds = RetryAfterSeconds(response, DateTimeOffset.UtcNow) };
            }

            if (statusCode < 200 || statusCode >= 300)
            {
                string snippet = ScrubAndBoundSnippet(responseText, request.ApiKey);
                // Read from the whole reply: the snippet may cut the marker off.
                bool tooLarge = IsSizeRefusal(statusCode, responseText);
                return Error(
                    sw,
                    statusCode,
                    tooLarge ? AssistantTransportErrorKind.RequestTooLarge : AssistantTransportErrorKind.ProviderError,
                    $"ASSISTANT-HTTP-{statusCode}",
                    $"Provider returned HTTP {statusCode}: {snippet}") with
                {
                    RetryAfterSeconds = statusCode >= 500 ? RetryAfterSeconds(response, DateTimeOffset.UtcNow) : null,
                    ProviderErrorCode = tooLarge ? ProviderCode(responseText) : null
                };
            }

            var parsedUnary = ParseProviderResponse(request.ProviderKind, responseText, request.ApiKey, statusCode, sw) with { UsageIsFinal = true };
            if (parsedUnary.Succeeded)
            {
                ReportStreamProgress(
                    request,
                    LlmStreamPhase.Completed,
                    sw,
                    1,
                    0,
                    parsedUnary.RawText?.Length ?? 0,
                    parsedUnary.UsageInputTokens,
                    parsedUnary.UsageOutputTokens,
                    parsedUnary.UsageThoughtsTokens);
            }
            return parsedUnary;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Error(
                sw,
                null,
                AssistantTransportErrorKind.Timeout,
                "ASSISTANT-TIMEOUT",
                $"Request timed out after {timeoutSec} s (first-use structured-output schema compilation can take longer — retry or raise the timeout in Assistant settings). Manual workflow is unaffected.");
        }
        catch (DecoderFallbackException)
        {
            return Error(sw, null, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "Invalid UTF-8.");
        }
        // A connection that breaks after the first bytes is an IOException, not an HttpRequestException.
        catch (IOException ex)
        {
            return Error(sw, null, AssistantTransportErrorKind.NetworkUnavailable, "ASSISTANT-NETWORK", ScrubSecrets(ex.Message, request.ApiKey));
        }
        catch (HttpRequestException ex)
        {
            return Error(
                sw,
                ex.StatusCode is { } sc ? (int)sc : null,
                AssistantTransportErrorKind.NetworkUnavailable,
                "ASSISTANT-NETWORK",
                ScrubSecrets(ex.Message, request.ApiKey));
        }
    }

    public void Dispose()
    {
        if (ownsClient)
            httpClient.Dispose();
    }

    internal static bool UsesOpenAiResponsesApi(string? endpointUrl) =>
        Uri.TryCreate((endpointUrl ?? "").Trim(), UriKind.Absolute, out var uri) && UsesOpenAiResponsesApi(uri);

    internal static bool UsesOpenAiResponsesApi(Uri baseUri)
    {
        string path = baseUri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return false;
        if (path.EndsWith("/responses", StringComparison.OrdinalIgnoreCase))
            return true;
        return string.Equals(baseUri.DnsSafeHost, "api.openai.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOpenAiReasoningModel(string modelId) =>
        Regex.IsMatch(modelId.Trim(), @"\A(?:o[134](?:[-.]|\z)|gpt-[56](?:[-.]|\z))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Uri BuildTargetUri(Uri baseUri, AssistantProviderKind providerKind, string modelId, bool useStreaming = false)
    {
        string suffix = providerKind switch
        {
            AssistantProviderKind.Anthropic => "/v1/messages",
            AssistantProviderKind.OpenAiCompatible => UsesOpenAiResponsesApi(baseUri) ? "/v1/responses" : "/v1/chat/completions",
            AssistantProviderKind.GoogleGemini => useStreaming
                ? "/v1beta/models/" + Uri.EscapeDataString(modelId) + ":streamGenerateContent?alt=sse"
                : "/v1beta/models/" + Uri.EscapeDataString(modelId) + ":generateContent",
            AssistantProviderKind.XaiGrok => "/v1/chat/completions",
            _ => throw new ContractError(AssistantSettings.UnknownProviderCode)
        };
        string raw = baseUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (providerKind == AssistantProviderKind.GoogleGemini && useStreaming &&
            raw.EndsWith(":generateContent", StringComparison.OrdinalIgnoreCase))
        {
            return new(raw[..^":generateContent".Length] + ":streamGenerateContent?alt=sse");
        }
        if (raw.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return new(raw);
        if (providerKind == AssistantProviderKind.OpenAiCompatible &&
            (raw.EndsWith("/responses", StringComparison.OrdinalIgnoreCase) ||
             raw.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)))
            return new(raw);
        if (raw.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) raw = raw[..^3];
        return new(raw + suffix);
    }

    // simplify: a fixed allowlist of Anthropic model ids documented to accept output_config.format JSON outputs (claude-api
    // skill, tool-use-concepts.md "Structured Outputs"); every other model gets the prompt contract only. Ceiling: this list;
    // upgrade trigger: a model the user selects that supports JSON outputs but is missing here, or a Models API capability lookup.
    // assume: the key's organization is not CMEK-enabled; if it is, Fable/Mythos reject output_config with HTTP 400 (seen as
    // ASSISTANT-HTTP-400); confirm with a live call on such an org.
    private static readonly string[] NativeJsonSchemaModels =
    [
        "claude-fable-5", "claude-fable-5-1", "claude-fable-5-2",
        "claude-mythos-5", "claude-mythos-5-1", "claude-mythos-5-2",
        "claude-opus-5-5", "claude-opus-5", "claude-opus-4-8", "claude-opus-4-5", "claude-opus-4-1",
        "claude-sonnet-5-5", "claude-sonnet-5",
        "claude-haiku-5-5", "claude-haiku-4-5"
    ];

    private static readonly Regex DatedSnapshotSuffix = new(@"^-\d{8}$", RegexOptions.CultureInvariant);

    /// <summary>Zero means no wall-clock duration timeout; positive values clamp to [MinTimeoutSeconds, MaxTimeoutSeconds].</summary>
    internal static int EffectiveTimeoutSeconds(int requestedSeconds) =>
        requestedSeconds == AssistantSettings.NoTimeoutSeconds
            ? AssistantSettings.NoTimeoutSeconds
            : Math.Clamp(requestedSeconds, AssistantSettings.MinTimeoutSeconds, AssistantSettings.MaxTimeoutSeconds);

    internal static bool SupportsNativeJsonSchema(string modelId)
    {
        string id = modelId.Trim();
        foreach (string listed in NativeJsonSchemaModels)
        {
            if (string.Equals(id, listed, StringComparison.Ordinal) ||
                (id.StartsWith(listed, StringComparison.Ordinal) && DatedSnapshotSuffix.IsMatch(id[listed.Length..])))
                return true;
        }
        return false;
    }

    private static string EnsureJsonKeywordForJsonObjectMode(string systemPrompt, string userPrompt)
    {
        if (systemPrompt.Contains("json", StringComparison.OrdinalIgnoreCase) ||
            userPrompt.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return systemPrompt;
        }
        return string.IsNullOrWhiteSpace(systemPrompt)
            ? "Respond with a valid JSON object."
            : systemPrompt + "\nRespond with a valid JSON object.";
    }

    private static byte[] BuildRequestBody(LlmTransportRequest request, bool useOpenAiResponses, bool useStreaming = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            switch (request.ProviderKind)
            {
                case AssistantProviderKind.GoogleGemini:
                    // Verified live 2026-12-22 on https://generativelanguage.googleapis.com (gemini-4-carbon eval v3.0 receipt f7173951, 0 failures).
                    writer.WriteStartObject("systemInstruction");
                    WriteTextParts("parts", null, request.Payload.SystemPrompt, null);
                    writer.WriteEndObject();
                    writer.WriteStartArray("contents");
                    writer.WriteStartObject();
                    writer.WriteString("role", "user");
                    WriteTextParts("parts", null, request.Payload.UserPrompt, request.Payload.QuotedContext);
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    writer.WriteStartObject("generationConfig");
                    writer.WriteNumber("temperature", 0);
                    writer.WriteNumber("maxOutputTokens", request.PerRequestMaxTokens);
                    writer.WriteString("responseMimeType", "application/json");
                    if (request.ResponseJsonSchema is { } geminiSchema)
                    {
                        writer.WritePropertyName("responseJsonSchema");
                        writer.WriteRawValue(geminiSchema);
                    }
                    writer.WriteEndObject();
                    break;
                case AssistantProviderKind.Anthropic:
                    writer.WriteString("model", request.ModelId.Trim());
                    writer.WriteNumber("max_tokens", request.PerRequestMaxTokens);
                    if (useStreaming)
                        writer.WriteBoolean("stream", true);
                    if (request.ResponseJsonSchema is { } schema && SupportsNativeJsonSchema(request.ModelId))
                    {
                        writer.WriteStartObject("output_config");
                        writer.WriteStartObject("format");
                        writer.WriteString("type", "json_schema");
                        writer.WritePropertyName("schema");
                        writer.WriteRawValue(schema);
                        writer.WriteEndObject();
                        writer.WriteEndObject();
                    }
                    writer.WriteString("system", request.Payload.SystemPrompt);
                    writer.WriteStartArray("messages");
                    writer.WriteStartObject();
                    writer.WriteString("role", "user");
                    WriteUserContent("text");
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    break;
                case AssistantProviderKind.OpenAiCompatible:
                    if (useOpenAiResponses)
                    {
                        // Verified live 2026-12-22 against https://api.openai.com/v1/responses: text.format.type="json_object"
                        // validates param="input" (ignoring top-level "instructions") for the substring "json".
                        string developerPrompt = EnsureJsonKeywordForJsonObjectMode(
                            request.Payload.SystemPrompt, request.Payload.UserPrompt);
                        writer.WriteString("model", request.ModelId.Trim());
                        writer.WriteBoolean("store", false);
                        if (useStreaming)
                            writer.WriteBoolean("stream", true);
                        writer.WriteStartArray("input");
                        writer.WriteStartObject();
                        writer.WriteString("role", "developer");
                        writer.WriteString("content", developerPrompt);
                        writer.WriteEndObject();
                        writer.WriteStartObject();
                        writer.WriteString("role", "user");
                        WriteUserContent("input_text");
                        writer.WriteEndObject();
                        writer.WriteEndArray();
                        writer.WriteNumber("max_output_tokens", request.PerRequestMaxTokens);
                        writer.WriteStartObject("text");
                        writer.WriteStartObject("format");
                        writer.WriteString("type", "json_object");
                        writer.WriteEndObject();
                        writer.WriteEndObject();
                    }
                    else
                    {
                        string trimmedModel = request.ModelId.Trim();
                        string systemPrompt = EnsureJsonKeywordForJsonObjectMode(
                            request.Payload.SystemPrompt, request.Payload.UserPrompt);
                        writer.WriteString("model", trimmedModel);
                        writer.WriteNumber(
                            IsOpenAiReasoningModel(trimmedModel) ? "max_completion_tokens" : "max_tokens",
                            request.PerRequestMaxTokens);
                        if (useStreaming)
                        {
                            writer.WriteBoolean("stream", true);
                            writer.WriteStartObject("stream_options");
                            writer.WriteBoolean("include_usage", true);
                            writer.WriteEndObject();
                        }
                        writer.WriteStartObject("response_format");
                        writer.WriteString("type", "json_object");
                        writer.WriteEndObject();
                        writer.WriteStartArray("messages");
                        writer.WriteStartObject();
                        writer.WriteString("role", "system");
                        writer.WriteString("content", systemPrompt);
                        writer.WriteEndObject();
                        writer.WriteStartObject();
                        writer.WriteString("role", "user");
                        WriteUserContent("text");
                        writer.WriteEndObject();
                        writer.WriteEndArray();
                    }
                    break;
                case AssistantProviderKind.XaiGrok:
                {
                    string grokSystemPrompt = EnsureJsonKeywordForJsonObjectMode(
                        request.Payload.SystemPrompt, request.Payload.UserPrompt);
                    writer.WriteString("model", request.ModelId.Trim());
                    // Optional here: without it xAI allows 128,000 visible tokens and does not count the reasoning.
                    if (request.PerRequestMaxTokens != CouncilModelTable.NotSent)
                        writer.WriteNumber("max_completion_tokens", request.PerRequestMaxTokens);
                    writer.WriteNumber("temperature", 0);
                    if (useStreaming)
                    {
                        writer.WriteBoolean("stream", true);
                        writer.WriteStartObject("stream_options");
                        writer.WriteBoolean("include_usage", true);
                        writer.WriteEndObject();
                    }
                    writer.WriteStartObject("response_format");
                    writer.WriteString("type", "json_object");
                    writer.WriteEndObject();
                    writer.WriteStartArray("messages");
                    writer.WriteStartObject();
                    writer.WriteString("role", "system");
                    writer.WriteString("content", grokSystemPrompt);
                    writer.WriteEndObject();
                    writer.WriteStartObject();
                    writer.WriteString("role", "user");
                    WriteUserContent("text");
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    break;
                }
                default: throw new ContractError(AssistantSettings.UnknownProviderCode);
            }

            void WriteUserContent(string type)
            {
                if (request.Payload.QuotedContext is { } context)
                    WriteTextParts("content", type, request.Payload.UserPrompt, context);
                else
                    writer.WriteString("content", request.Payload.UserPrompt);
            }

            void WriteTextParts(string property, string? type, string first, string? second)
            {
                writer.WriteStartArray(property);
                WriteTextPart(first, type);
                if (!string.IsNullOrEmpty(second)) WriteTextPart(second, type);
                writer.WriteEndArray();
            }

            void WriteTextPart(string text, string? type)
            {
                writer.WriteStartObject();
                if (type is not null) writer.WriteString("type", type);
                writer.WriteString("text", text);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private static void ReportStreamProgress(
        LlmTransportRequest request,
        LlmStreamPhase phase,
        Stopwatch sw,
        int eventsReceived,
        int reasoningChars,
        int outputChars,
        int? usageIn = null,
        int? usageOut = null,
        int? usageThoughts = null)
    {
        if (request.OnStreamProgress is not { } cb)
            return;
        try
        {
            cb(new LlmStreamProgress(
                ProviderKind: request.ProviderKind,
                ModelId: request.ModelId,
                Phase: phase,
                ElapsedMs: sw.ElapsedMilliseconds,
                EventsReceived: eventsReceived,
                ReasoningChars: reasoningChars,
                OutputChars: outputChars,
                UsageInputTokens: usageIn,
                UsageOutputTokens: usageOut,
                UsageThoughtsTokens: usageThoughts));
        }
        catch
        {
            // Telemetry observer exceptions must never abort transport I/O.
        }
    }

    private static readonly HashSet<string> KnownStopReasons = new(StringComparer.Ordinal)
    {
        "end_turn", "max_tokens", "stop_sequence", "tool_use", "pause_turn", "refusal", "schema_enforcement_failed", // Anthropic
        "stop", "length", "content_filter", "tool_calls", // chat completions
        "completed", "failed", "cancelled", "incomplete", "incomplete: max_output_tokens", "incomplete: content_filter", // OpenAI responses
        "STOP", "MAX_TOKENS", "SAFETY", "RECITATION", "LANGUAGE", "BLOCKLIST", "PROHIBITED_CONTENT", "SPII", "OTHER" // Gemini
    };

    private sealed class StreamCourse
    {
        public string? StopReason;
        public bool FinalUsage;
        public long? FirstEventMs, FirstTextMs;
    }

    // The error types and codes of the four providers that name their own trouble, not a fault of the request.
    private static bool IsTemporary(JsonElement error)
    {
        if (error.ValueKind != JsonValueKind.Object) return false;
        bool Named(string name) => StringProperty(error, name)?.ToLowerInvariant() is "overloaded_error" or "api_error" or "rate_limit_error" or "timeout_error"
            or "server_error" or "internal_server_error" or "rate_limit_exceeded" or "service_unavailable" or "unavailable" or "internal" or "resource_exhausted" or "deadline_exceeded";
        return Named("type") || Named("code") || Named("status") ||
            error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out int number) && number is 408 or 429 or (>= 500 and <= 599);
    }

    private async Task<LlmTransportResponse> ReadAndParseSseAsync(
        LlmTransportRequest request,
        HttpContent content,
        int statusCode,
        Stopwatch sw,
        StreamCourse course,
        CancellationToken ct)
    {
        bool useOpenAiResponses = request.ProviderKind == AssistantProviderKind.OpenAiCompatible &&
            UsesOpenAiResponsesApi(request.EndpointUrl);

        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var boundedStream = new BoundedReadStream(stream, MaxSseStreamBytes, MaxSseLineBytes);
        using var reader = new StreamReader(
            boundedStream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 16_384,
            leaveOpen: false);

        var outputSb = new StringBuilder();
        var dataSb = new StringBuilder();
        string eventName = "";
        int outputUtf8Bytes = 0;
        int eventsReceived = 0;
        int reasoningChars = 0;
        int? inputTokens = null;
        int? outputTokens = null;
        int? thoughtsTokens = null;
        string? stopOrFinishReason = null;
        string? geminiBlockReason = null;
        JsonElement? completedOpenAiResponse = null;
        string openAiEnd = "";
        bool sawJsonFrame = false;
        // Set by the provider's own closing event: message_stop, or the finish reason of Gemini and of a chat completion.
        bool closed = false;
        var activePhase = LlmStreamPhase.Connected;
        long lastProgressReportMs = -1000;

        void AppendOutputText(string chunk)
        {
            if (string.IsNullOrEmpty(chunk)) return;
            course.FirstTextMs ??= sw.ElapsedMilliseconds;
            outputSb.Append(chunk);
            outputUtf8Bytes += Encoding.UTF8.GetByteCount(chunk);
        }

        void MaybeEmitProgress(bool force = false)
        {
            long nowMs = sw.ElapsedMilliseconds;
            if (force || nowMs - lastProgressReportMs >= 200)
            {
                lastProgressReportMs = nowMs;
                ReportStreamProgress(
                    request,
                    activePhase,
                    sw,
                    eventsReceived,
                    reasoningChars,
                    outputSb.Length,
                    inputTokens,
                    outputTokens,
                    thoughtsTokens);
            }
        }

        LlmTransportResponse? ProcessFrame(string evt, string rawData)
        {
            eventsReceived++;
            course.FirstEventMs ??= sw.ElapsedMilliseconds;
            string data = rawData.Trim();
            if (data.Length == 0)
            {
                MaybeEmitProgress();
                return null;
            }
            if (string.Equals(data, "[DONE]", StringComparison.Ordinal))
            {
                MaybeEmitProgress(force: true);
                return null;
            }

            using var doc = JsonDocument.Parse(data, StrictResponse);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "SSE data frame was not a JSON object.");

            sawJsonFrame = true;
            string frameType = StringProperty(root, "type") ?? evt;

            if (string.Equals(frameType, "error", StringComparison.OrdinalIgnoreCase) ||
                (root.TryGetProperty("error", out var rootErr) && rootErr.ValueKind == JsonValueKind.Object &&
                 !string.Equals(frameType, "response.completed", StringComparison.Ordinal)))
            {
                string errText = root.TryGetProperty("error", out var errEl)
                    ? (errEl.ValueKind == JsonValueKind.Object ? StringProperty(errEl, "message") ?? errEl.GetRawText() : errEl.GetRawText())
                    : data;
                return Error(sw, statusCode, AssistantTransportErrorKind.ProviderError, "ASSISTANT-PROVIDER-ERROR",
                    ScrubAndBoundSnippet(errText, request.ApiKey)) with { Temporary = IsTemporary(errEl.ValueKind == JsonValueKind.Object ? errEl : root) };
            }

            switch (request.ProviderKind)
            {
                case AssistantProviderKind.Anthropic:
                {
                    if (frameType == "message_start" &&
                        root.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.Object &&
                        msgEl.TryGetProperty("usage", out var uStart) && uStart.ValueKind == JsonValueKind.Object)
                    {
                        if (uStart.TryGetProperty("input_tokens", out var inEl) && inEl.TryGetInt32(out int iv)) inputTokens = iv;
                        if (uStart.TryGetProperty("output_tokens", out var outEl) && outEl.TryGetInt32(out int ov)) outputTokens = ov;
                    }
                    else if (frameType == "content_block_start" &&
                             root.TryGetProperty("content_block", out var cb) && cb.ValueKind == JsonValueKind.Object)
                    {
                        string? cbType = StringProperty(cb, "type");
                        if (cbType == "thinking")
                        {
                            activePhase = LlmStreamPhase.Thinking;
                            MaybeEmitProgress(force: true);
                        }
                        else if (cbType == "text")
                        {
                            activePhase = LlmStreamPhase.ReceivingJson;
                            MaybeEmitProgress(force: true);
                        }
                    }
                    else if (frameType == "content_block_delta" &&
                             root.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object)
                    {
                        string? dType = StringProperty(delta, "type");
                        if (dType == "thinking_delta")
                        {
                            reasoningChars += (StringProperty(delta, "thinking") ?? "").Length;
                            activePhase = LlmStreamPhase.Thinking;
                        }
                        else if (dType == "text_delta" && StringProperty(delta, "text") is { } txt)
                        {
                            AppendOutputText(txt);
                            activePhase = LlmStreamPhase.ReceivingJson;
                        }
                    }
                    else if (frameType == "message_stop") closed = true;
                    else if (frameType == "message_delta")
                    {
                        if (root.TryGetProperty("delta", out var mDelta) && mDelta.ValueKind == JsonValueKind.Object &&
                            StringProperty(mDelta, "stop_reason") is { Length: > 0 } sr)
                        {
                            stopOrFinishReason = course.StopReason = sr;
                        }
                        if (root.TryGetProperty("usage", out var uDelta) && uDelta.ValueKind == JsonValueKind.Object)
                        {
                            if (uDelta.TryGetProperty("input_tokens", out var inEl) && inEl.TryGetInt32(out int iv)) inputTokens = iv;
                            if (uDelta.TryGetProperty("output_tokens", out var outEl) && outEl.TryGetInt32(out int ov)) outputTokens = ov;
                            thoughtsTokens = ThinkingTokens(uDelta) ?? thoughtsTokens;
                            course.FinalUsage |= stopOrFinishReason != null && uDelta.TryGetProperty("output_tokens", out _);
                        }
                    }
                    break;
                }
                case AssistantProviderKind.GoogleGemini:
                {
                    if (root.TryGetProperty("usageMetadata", out var usage) && usage.ValueKind == JsonValueKind.Object)
                    {
                        if (usage.TryGetProperty("promptTokenCount", out var pEl) && pEl.TryGetInt32(out int pv) && pv >= 0) inputTokens = pv;
                        if (usage.TryGetProperty("candidatesTokenCount", out var cEl) && cEl.TryGetInt32(out int cv) && cv >= 0) outputTokens = cv;
                        if (usage.TryGetProperty("thoughtsTokenCount", out var tEl) && tEl.TryGetInt32(out int tv) && tv >= 0) thoughtsTokens = tv;
                    }
                    if (root.TryGetProperty("promptFeedback", out var fb) && fb.ValueKind == JsonValueKind.Object &&
                        StringProperty(fb, "blockReason") is { Length: > 0 } br)
                    {
                        (geminiBlockReason, closed) = (br, true);
                    }
                    if (root.TryGetProperty("candidates", out var cands) && cands.ValueKind == JsonValueKind.Array &&
                        cands.GetArrayLength() > 0 && cands[0].ValueKind == JsonValueKind.Object)
                    {
                        var cand = cands[0];
                        if (StringProperty(cand, "finishReason") is { Length: > 0 } fr)
                            (stopOrFinishReason, course.StopReason, closed) = (fr, fr, true);
                        if (cand.TryGetProperty("content", out var cObj) && cObj.ValueKind == JsonValueKind.Object &&
                            cObj.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var part in parts.EnumerateArray())
                            {
                                if (part.ValueKind != JsonValueKind.Object) continue;
                                bool isThought = part.TryGetProperty("thought", out var thEl) && thEl.ValueKind == JsonValueKind.True;
                                string? pText = StringProperty(part, "text");
                                if (isThought)
                                {
                                    reasoningChars += (pText ?? "").Length;
                                    activePhase = LlmStreamPhase.Thinking;
                                }
                                else if (!string.IsNullOrEmpty(pText))
                                {
                                    AppendOutputText(pText);
                                    activePhase = LlmStreamPhase.ReceivingJson;
                                }
                            }
                        }
                    }
                    course.FinalUsage |= closed && root.TryGetProperty("usageMetadata", out _);
                    break;
                }
                case AssistantProviderKind.OpenAiCompatible when useOpenAiResponses || frameType.StartsWith("response.", StringComparison.Ordinal):
                {
                    if (frameType == "response.output_item.added" &&
                        root.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object)
                    {
                        string? itemType = StringProperty(item, "type");
                        if (itemType == "reasoning")
                        {
                            activePhase = LlmStreamPhase.Thinking;
                            MaybeEmitProgress(force: true);
                        }
                        else if (itemType == "message")
                        {
                            activePhase = LlmStreamPhase.ReceivingJson;
                            MaybeEmitProgress(force: true);
                        }
                    }
                    else if (frameType is "response.reasoning_summary_text.delta" or "response.reasoning_text.delta")
                    {
                        reasoningChars += (StringProperty(root, "delta") ?? "").Length;
                        activePhase = LlmStreamPhase.Thinking;
                    }
                    else if (frameType == "response.output_text.delta" && StringProperty(root, "delta") is { } dTxt)
                    {
                        AppendOutputText(dTxt);
                        activePhase = LlmStreamPhase.ReceivingJson;
                    }
                    else if (frameType is "response.completed" or "response.incomplete" or "response.failed" &&
                             root.TryGetProperty("response", out var respEl) && respEl.ValueKind == JsonValueKind.Object)
                    {
                        completedOpenAiResponse = respEl.Clone();
                        openAiEnd = frameType["response.".Length..];
                        course.FinalUsage = respEl.TryGetProperty("usage", out var whole) && whole.ValueKind == JsonValueKind.Object;
                        // "incomplete" alone does not say whether a limit or a filter ended the reply.
                        course.StopReason = (StringProperty(respEl, "status") ?? openAiEnd) + (respEl.TryGetProperty("incomplete_details", out var why) &&
                            why.ValueKind == JsonValueKind.Object && StringProperty(why, "reason") is { Length: > 0 } cause ? ": " + cause : "");
                    }
                    break;
                }
                case AssistantProviderKind.OpenAiCompatible:
                case AssistantProviderKind.XaiGrok:
                {
                    if (root.TryGetProperty("usage", out var uChat) && uChat.ValueKind == JsonValueKind.Object)
                    {
                        if (uChat.TryGetProperty("prompt_tokens", out var pEl) && pEl.TryGetInt32(out int pv) && pv >= 0) inputTokens = pv;
                        if (uChat.TryGetProperty("completion_tokens", out var cEl) && cEl.TryGetInt32(out int cv) && cv >= 0) outputTokens = cv;
                        if (uChat.TryGetProperty("completion_tokens_details", out var det) && det.ValueKind == JsonValueKind.Object &&
                            det.TryGetProperty("reasoning_tokens", out var rEl) && rEl.TryGetInt32(out int rv) && rv >= 0)
                            thoughtsTokens = rv;
                    }
                    if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array &&
                        choices.GetArrayLength() > 0 && choices[0].ValueKind == JsonValueKind.Object)
                    {
                        var c0 = choices[0];
                        if (StringProperty(c0, "finish_reason") is { Length: > 0 } fr)
                            (stopOrFinishReason, course.StopReason, closed) = (fr, fr, true);
                        if (c0.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object)
                        {
                            string? rChunk = StringProperty(delta, "reasoning_content") ?? StringProperty(delta, "reasoning");
                            if (!string.IsNullOrEmpty(rChunk))
                            {
                                reasoningChars += rChunk.Length;
                                activePhase = LlmStreamPhase.Thinking;
                            }
                            if (StringProperty(delta, "content") is { Length: > 0 } cChunk)
                            {
                                AppendOutputText(cChunk);
                                activePhase = LlmStreamPhase.ReceivingJson;
                            }
                        }
                    }
                    // The usage chunk of a chat completion follows the one with the finish reason.
                    course.FinalUsage |= closed && root.TryGetProperty("usage", out var last) && last.ValueKind == JsonValueKind.Object;
                    break;
                }
                default:
                    throw new ContractError(AssistantSettings.UnknownProviderCode);
            }

            if (outputUtf8Bytes > MaxResponseBytes)
            {
                return Error(sw, statusCode, AssistantTransportErrorKind.ResponseTooLarge, "ASSISTANT-RESPONSE-TOO-LARGE",
                    $"Provider response exceeded the {MaxResponseBytes} byte limit.");
            }

            MaybeEmitProgress();
            return null;
        }

        try
        {
            while (true)
            {
                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null)
                    break;

                if (line.Length == 0)
                {
                    if (dataSb.Length > 0)
                    {
                        string frameData = dataSb.ToString();
                        string frameEvt = eventName;
                        dataSb.Clear();
                        eventName = "";
                        bool isDone = string.Equals(frameData.Trim(), "[DONE]", StringComparison.Ordinal);
                        if (ProcessFrame(frameEvt, frameData) is { } earlyErr)
                            return earlyErr;
                        if (isDone)
                            break;
                    }
                    continue;
                }

                if (line[0] == ':')
                {
                    eventsReceived++;
                    MaybeEmitProgress();
                    continue;
                }

                if (line.StartsWith("event:", StringComparison.Ordinal))
                {
                    eventName = line["event:".Length..].Trim();
                }
                else if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    string payloadPart = line["data:".Length..];
                    if (payloadPart.StartsWith(' '))
                        payloadPart = payloadPart[1..];
                    if (dataSb.Length > 0)
                        dataSb.Append('\n');
                    dataSb.Append(payloadPart);
                }
            }

            if (dataSb.Length > 0)
            {
                if (ProcessFrame(eventName, dataSb.ToString()) is { } tailErr)
                    return tailErr;
            }
        }
        catch (SseStreamTooLargeException)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.ResponseTooLarge, "ASSISTANT-RESPONSE-TOO-LARGE",
                $"Provider SSE stream exceeded {MaxSseStreamBytes} bytes, or one line of it {MaxSseLineBytes} bytes.");
        }
        catch (JsonException ex)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE",
                ScrubSecrets(ex.Message, request.ApiKey));
        }

        if (!sawJsonFrame)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE",
                "Provider SSE stream ended without any JSON frames.");
        }

        if (completedOpenAiResponse is { } oaiFinal)
        {
            // The name of the event says how the reply ended. Its text is an answer only after "completed".
            var parsedOai = ParseOpenAiResponses(oaiFinal, request.ApiKey, statusCode, sw, openAiEnd == "completed" ? null : openAiEnd);
            bool isWhole = openAiEnd == "completed" && StringProperty(oaiFinal, "status") is null or "completed";
            if (!isWhole && (parsedOai.Succeeded || parsedOai.ErrorCode == "ASSISTANT-MALFORMED-RESPONSE")) return Cut(sw, statusCode);
            if (!parsedOai.Succeeded && parsedOai.ErrorCode == "ASSISTANT-MALFORMED-RESPONSE" && outputSb.Length > 0)
            {
                parsedOai = new LlmTransportResponse(
                    Succeeded: true,
                    RawText: outputSb.ToString(),
                    UsageInputTokens: parsedOai.UsageInputTokens,
                    UsageOutputTokens: parsedOai.UsageOutputTokens,
                    DurationMs: sw.ElapsedMilliseconds,
                    HttpStatusCode: statusCode,
                    ErrorKind: AssistantTransportErrorKind.None,
                    ErrorCode: null,
                    ErrorMessage: null,
                    UsageThoughtsTokens: parsedOai.UsageThoughtsTokens);
            }
            if (parsedOai.Succeeded && Encoding.UTF8.GetByteCount(parsedOai.RawText ?? "") > MaxResponseBytes)
            {
                return Error(sw, statusCode, AssistantTransportErrorKind.ResponseTooLarge, "ASSISTANT-RESPONSE-TOO-LARGE",
                    $"Provider response exceeded the {MaxResponseBytes} byte limit.");
            }
            activePhase = LlmStreamPhase.Completed;
            ReportStreamProgress(request, LlmStreamPhase.Completed, sw, eventsReceived, reasoningChars, outputSb.Length,
                parsedOai.UsageInputTokens, parsedOai.UsageOutputTokens, parsedOai.UsageThoughtsTokens);
            return parsedOai;
        }

        // Valid text and a clean end prove nothing: only the provider can say that this was the whole reply.
        // A stated failure needs no closing event: it is no answer either way, and its own reason says more than "cut".
        if (!closed && stopOrFinishReason is not ("max_tokens" or "refusal")) return Cut(sw, statusCode);

        switch (request.ProviderKind)
        {
            case AssistantProviderKind.Anthropic:
                if (IncompleteReply(stopOrFinishReason, truncated: "max_tokens", refused: "refusal", sw, statusCode, inputTokens, outputTokens) is { } antInc)
                    return antInc with { UsageThoughtsTokens = thoughtsTokens };
                break;
            case AssistantProviderKind.GoogleGemini:
                if (!string.IsNullOrEmpty(geminiBlockReason))
                    return (IncompleteReply(geminiBlockReason, "MAX_TOKENS", geminiBlockReason, sw, statusCode, inputTokens, outputTokens)
                        ?? Error(sw, statusCode, AssistantTransportErrorKind.IncompleteResponse, "ASSISTANT-MODEL-REFUSED", "The model declined to answer this request. Manual workflow is unaffected."))
                        with { UsageInputTokens = inputTokens, UsageOutputTokens = outputTokens, UsageThoughtsTokens = thoughtsTokens };
                if (!string.IsNullOrEmpty(stopOrFinishReason) && !string.Equals(stopOrFinishReason, "STOP", StringComparison.Ordinal))
                    return (IncompleteReply(stopOrFinishReason, "MAX_TOKENS", stopOrFinishReason, sw, statusCode, inputTokens, outputTokens)
                        ?? Error(sw, statusCode, AssistantTransportErrorKind.IncompleteResponse, "ASSISTANT-MODEL-REFUSED", "The model declined to answer this request. Manual workflow is unaffected."))
                        with { UsageInputTokens = inputTokens, UsageOutputTokens = outputTokens, UsageThoughtsTokens = thoughtsTokens };
                if (string.IsNullOrWhiteSpace(outputSb.ToString()))
                    return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "Expected one Gemini text answer.")
                        with { UsageInputTokens = inputTokens, UsageOutputTokens = outputTokens, UsageThoughtsTokens = thoughtsTokens };
                break;
            case AssistantProviderKind.OpenAiCompatible:
            case AssistantProviderKind.XaiGrok:
                if (IncompleteReply(stopOrFinishReason, truncated: "length", refused: "content_filter", sw, statusCode, inputTokens, outputTokens) is { } chatInc)
                    return chatInc with { UsageThoughtsTokens = thoughtsTokens };
                if (outputSb.Length == 0 && stopOrFinishReason is null)
                    return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "SSE stream contained no completion content.");
                break;
        }

        // Every other end is no whole reply: a pause, a tool call, a reason that nobody knows, or none.
        if (stopOrFinishReason is not ("end_turn" or "stop_sequence" or "STOP" or "stop")) return Cut(sw, statusCode);

        string assembled = outputSb.ToString();
        activePhase = LlmStreamPhase.Completed;
        ReportStreamProgress(request, LlmStreamPhase.Completed, sw, eventsReceived, reasoningChars, assembled.Length,
            inputTokens, outputTokens, thoughtsTokens);

        return new LlmTransportResponse(
            Succeeded: true,
            RawText: assembled,
            UsageInputTokens: inputTokens,
            UsageOutputTokens: outputTokens,
            DurationMs: sw.ElapsedMilliseconds,
            HttpStatusCode: statusCode,
            ErrorKind: AssistantTransportErrorKind.None,
            ErrorCode: null,
            ErrorMessage: null,
            UsageThoughtsTokens: thoughtsTokens);
    }

    private static LlmTransportResponse Cut(Stopwatch sw, int statusCode) =>
        Error(sw, statusCode, AssistantTransportErrorKind.NetworkUnavailable, "ASSISTANT-STREAM-CUT", "The reply ended before the provider closed it as whole.");

    private sealed class SseStreamTooLargeException : IOException;

    private sealed class BoundedReadStream(Stream inner, int maxBytes, int maxLineBytes) : Stream
    {
        private long totalBytesRead, lineBytesRead;

        private void Count(ReadOnlySpan<byte> read)
        {
            totalBytesRead += read.Length;
            int newline = read.LastIndexOf((byte)'\n');
            lineBytesRead = newline < 0 ? lineBytesRead + read.Length : read.Length - newline - 1;
            if (totalBytesRead > maxBytes || lineBytesRead > maxLineBytes) throw new SseStreamTooLargeException();
        }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, count);
            Count(buffer.AsSpan(offset, read));
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            Count(buffer.Span[..read]);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task<(bool WithinLimit, string Text)> ReadBoundedUtf8Async(
        HttpContent content,
        int maxBytes,
        CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        byte[] chunk = new byte[16_384];
        int total = 0;

        while (true)
        {
            int toRead = Math.Min(chunk.Length, maxBytes - total + 1);
            int read = await stream.ReadAsync(chunk.AsMemory(0, toRead), ct).ConfigureAwait(false);
            if (read == 0)
                break;

            total += read;
            if (total > maxBytes)
                return (false, "");

            ms.Write(chunk, 0, read);
        }

        return (true, new UTF8Encoding(false, true).GetString(ms.GetBuffer(), 0, (int)ms.Length));
    }

    private static LlmTransportResponse ParseProviderResponse(
        AssistantProviderKind providerKind,
        string responseText,
        string activeApiKey,
        int statusCode,
        Stopwatch sw)
    {
        try
        {
            using var doc = JsonDocument.Parse(responseText, StrictResponse);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "Provider response root was not a JSON object.");
            }

            switch (providerKind)
            {
                case AssistantProviderKind.GoogleGemini:
                    return ParseGemini(root, statusCode, sw);
                case AssistantProviderKind.XaiGrok:
                    return ParseXaiGrok(root, statusCode, sw);
                case AssistantProviderKind.Anthropic:
                {
                    if (!root.TryGetProperty("content", out var contentEl) || contentEl.ValueKind != JsonValueKind.Array)
                    {
                        return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "Anthropic response missing content array.");
                    }

                    var sb = new StringBuilder();
                    foreach (var block in contentEl.EnumerateArray())
                    {
                        if (block.ValueKind == JsonValueKind.Object &&
                            block.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String &&
                            string.Equals(typeEl.GetString(), "text", StringComparison.Ordinal) &&
                            block.TryGetProperty("text", out var textEl) && textEl.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(textEl.GetString());
                        }
                    }

                    int? inputTokens = null;
                    int? outputTokens = null;
                    int? thinkingTokens = null;
                    if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
                    {
                        thinkingTokens = ThinkingTokens(usageEl);
                        if (usageEl.TryGetProperty("input_tokens", out var inEl) && inEl.ValueKind == JsonValueKind.Number && inEl.TryGetInt32(out int inVal))
                            inputTokens = inVal;
                        if (usageEl.TryGetProperty("output_tokens", out var outEl) && outEl.ValueKind == JsonValueKind.Number && outEl.TryGetInt32(out int outVal))
                            outputTokens = outVal;
                    }

                    if (IncompleteReply(StringProperty(root, "stop_reason"), truncated: "max_tokens", refused: "refusal", sw, statusCode, inputTokens, outputTokens) is { } incomplete)
                        return incomplete with { UsageThoughtsTokens = thinkingTokens };

                    return new LlmTransportResponse(
                        Succeeded: true,
                        RawText: sb.ToString(),
                        UsageInputTokens: inputTokens,
                        UsageOutputTokens: outputTokens,
                        DurationMs: sw.ElapsedMilliseconds,
                        HttpStatusCode: statusCode,
                        ErrorKind: AssistantTransportErrorKind.None,
                        ErrorCode: null,
                        ErrorMessage: null,
                        UsageThoughtsTokens: thinkingTokens);
                }
                case AssistantProviderKind.OpenAiCompatible:
                {
                    if (!root.TryGetProperty("choices", out var choicesEl) &&
                        (StringProperty(root, "object") == "response" || root.TryGetProperty("output", out _) ||
                         StringProperty(root, "status") is "failed" or "incomplete"))
                    {
                        return ParseOpenAiResponses(root, activeApiKey, statusCode, sw);
                    }

                    if (!root.TryGetProperty("choices", out choicesEl) ||
                        choicesEl.ValueKind != JsonValueKind.Array ||
                        choicesEl.GetArrayLength() == 0)
                    {
                        return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "OpenAI-compatible response missing choices.");
                    }

                    var firstChoice = choicesEl[0];
                    if (firstChoice.ValueKind != JsonValueKind.Object || !firstChoice.TryGetProperty("message", out var msgEl) ||
                        msgEl.ValueKind != JsonValueKind.Object ||
                        !msgEl.TryGetProperty("content", out var contentEl) ||
                        contentEl.ValueKind != JsonValueKind.String)
                    {
                        return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "OpenAI-compatible response missing choices[0].message.content.");
                    }

                    int? promptTokens = null;
                    int? completionTokens = null;
                    int? reasoningTokens = null;
                    if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
                    {
                        if (usageEl.TryGetProperty("prompt_tokens", out var inEl) && inEl.ValueKind == JsonValueKind.Number && inEl.TryGetInt32(out int inVal))
                            promptTokens = inVal;
                        if (usageEl.TryGetProperty("completion_tokens", out var outEl) && outEl.ValueKind == JsonValueKind.Number && outEl.TryGetInt32(out int outVal))
                            completionTokens = outVal;
                        if (usageEl.TryGetProperty("completion_tokens_details", out var detEl) && detEl.ValueKind == JsonValueKind.Object &&
                            detEl.TryGetProperty("reasoning_tokens", out var rEl) && rEl.ValueKind == JsonValueKind.Number && rEl.TryGetInt32(out int rVal) && rVal >= 0)
                            reasoningTokens = rVal;
                    }

                    if (IncompleteReply(StringProperty(firstChoice, "finish_reason"), truncated: "length", refused: "content_filter", sw, statusCode, promptTokens, completionTokens) is { } incomplete)
                        return incomplete with { UsageThoughtsTokens = reasoningTokens };

                    return new LlmTransportResponse(
                        Succeeded: true,
                        RawText: contentEl.GetString() ?? "",
                        UsageInputTokens: promptTokens,
                        UsageOutputTokens: completionTokens,
                        DurationMs: sw.ElapsedMilliseconds,
                        HttpStatusCode: statusCode,
                        ErrorKind: AssistantTransportErrorKind.None,
                        ErrorCode: null,
                        ErrorMessage: null,
                        UsageThoughtsTokens: reasoningTokens);
                }
                default: throw new ContractError(AssistantSettings.UnknownProviderCode);
            }
        }
        catch (JsonException ex)
        {
            return Error(
                sw,
                statusCode,
                AssistantTransportErrorKind.MalformedResponse,
                "ASSISTANT-MALFORMED-RESPONSE",
                ScrubSecrets(ex.Message, activeApiKey));
        }
    }

    private static readonly JsonDocumentOptions StrictResponse = new() { MaxDepth = 16, AllowDuplicateProperties = false };

    /// <summary>The provider refused the request as too large for its model. The app itself sets no size limit (Ruling 399).</summary>
    private static bool IsSizeRefusal(int statusCode, string text) => statusCode == 413 || statusCode == 400 &&
        (text.Contains("context_length_exceeded", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("maximum context length", StringComparison.OrdinalIgnoreCase));

    /// <summary>The provider's own error code, or null. The reply is untrusted, so only a short plain token is taken.</summary>
    private static string? ProviderCode(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("error", out var error) ||
                error.ValueKind != JsonValueKind.Object) return null;
            string? code = StringProperty(error, "code") ?? StringProperty(error, "type") ?? StringProperty(error, "status");
            return code is { Length: > 0 and <= 64 } && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? code : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool IsQuotaExhausted(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        // Transient / retryable RPM & TPM throttling markers (including Gemini RESOURCE_EXHAUSTED RetryInfo) are NEVER terminal billing exhaustion.
        if (text.Contains("RetryInfo", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("retryDelay", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("PerMinute", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Please retry in", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("rate_limit_exceeded", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("rate_limit_error", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(text, StrictResponse);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var errEl))
            {
                if (errEl.ValueKind == JsonValueKind.Object)
                {
                    string? type = StringProperty(errEl, "type");
                    string? code = StringProperty(errEl, "code");
                    string? status = StringProperty(errEl, "status");
                    string? msg = StringProperty(errEl, "message");
                    if (string.Equals(type, "rate_limit_error", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, "rate_limit_exceeded", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                    if (string.Equals(status, "RESOURCE_EXHAUSTED", StringComparison.OrdinalIgnoreCase) &&
                        !text.Contains("BILLING_DISABLED", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                    if (string.Equals(type, "insufficient_quota", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, "insufficient_quota", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, "credit_balance_exhausted", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(code, "billing_hard_limit_reached", StringComparison.OrdinalIgnoreCase) ||
                        HasQuotaExhaustedPhrase(msg))
                    {
                        return true;
                    }
                }
                else if (errEl.ValueKind == JsonValueKind.String && HasQuotaExhaustedPhrase(errEl.GetString()))
                {
                    return true;
                }
            }
        }
        catch (JsonException) { }

        return HasQuotaExhaustedPhrase(text);
    }

    private static bool HasQuotaExhaustedPhrase(string? msg) =>
        !string.IsNullOrEmpty(msg) &&
        (msg.Contains("no credits remaining", StringComparison.OrdinalIgnoreCase) ||
         msg.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase) ||
         msg.Contains("credit balance is too low", StringComparison.OrdinalIgnoreCase) ||
         msg.Contains("out of credits", StringComparison.OrdinalIgnoreCase));

    /// <summary>The part of Anthropic's output_tokens that went to thinking. It is inside that count, not beside it.</summary>
    private static int? ThinkingTokens(JsonElement usage) => usage.TryGetProperty("output_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object &&
        details.TryGetProperty("thinking_tokens", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int tokens) && tokens >= 0 ? tokens : null;

    /// <param name="end">How the closing event of a stream says that it ended, when that is not "completed".</param>
    private static LlmTransportResponse ParseOpenAiResponses(JsonElement root, string activeApiKey, int statusCode, Stopwatch sw, string? end = null)
    {
        int? inputTokens = null;
        int? outputTokens = null;
        int? reasoningTokens = null;
        if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
        {
            if (usageEl.TryGetProperty("input_tokens", out var inEl) && inEl.ValueKind == JsonValueKind.Number && inEl.TryGetInt32(out int inVal) && inVal >= 0)
                inputTokens = inVal;
            if (usageEl.TryGetProperty("output_tokens", out var outEl) && outEl.ValueKind == JsonValueKind.Number && outEl.TryGetInt32(out int outVal) && outVal >= 0)
                outputTokens = outVal;
            if (usageEl.TryGetProperty("output_tokens_details", out var detEl) && detEl.ValueKind == JsonValueKind.Object &&
                detEl.TryGetProperty("reasoning_tokens", out var rEl) && rEl.ValueKind == JsonValueKind.Number && rEl.TryGetInt32(out int rVal) && rVal >= 0)
                reasoningTokens = rVal;
            else if (usageEl.TryGetProperty("reasoning_tokens", out var topREl) && topREl.ValueKind == JsonValueKind.Number && topREl.TryGetInt32(out int topRVal) && topRVal >= 0)
                reasoningTokens = topRVal;
        }

        string? status = end ?? StringProperty(root, "status");
        if (string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
            root.TryGetProperty("error", out var errObj) && errObj.ValueKind == JsonValueKind.Object)
        {
            string rawErrMsg = root.TryGetProperty("error", out var eo) && eo.ValueKind == JsonValueKind.Object
                ? StringProperty(eo, "message") ?? "OpenAI response failed."
                : "OpenAI response failed.";
            string safeErrMsg = ScrubAndBoundSnippet(rawErrMsg, activeApiKey);
            return Error(sw, statusCode, AssistantTransportErrorKind.ProviderError, "ASSISTANT-PROVIDER-ERROR", safeErrMsg) with
            {
                UsageInputTokens = inputTokens,
                UsageOutputTokens = outputTokens,
                UsageThoughtsTokens = reasoningTokens,
                Temporary = root.TryGetProperty("error", out var failure) && IsTemporary(failure)
            };
        }

        if (string.Equals(status, "incomplete", StringComparison.OrdinalIgnoreCase))
        {
            string reason = root.TryGetProperty("incomplete_details", out var inc) && inc.ValueKind == JsonValueKind.Object
                ? StringProperty(inc, "reason") ?? "max_output_tokens"
                : "max_output_tokens";
            string mapped = string.Equals(reason, "content_filter", StringComparison.OrdinalIgnoreCase) ? "content_filter" : "max_output_tokens";
            return IncompleteReply(mapped, truncated: "max_output_tokens", refused: "content_filter", sw, statusCode, inputTokens, outputTokens)! with
            {
                UsageThoughtsTokens = reasoningTokens
            };
        }

        var sb = new StringBuilder();
        if (root.TryGetProperty("output", out var outputArr) && outputArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in outputArr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string? itemType = StringProperty(item, "type");
                if (itemType == "message" && item.TryGetProperty("content", out var contentArr) && contentArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var part in contentArr.EnumerateArray())
                    {
                        if (part.ValueKind != JsonValueKind.Object) continue;
                        string? partType = StringProperty(part, "type");
                        if (partType == "refusal")
                        {
                            return IncompleteReply("refusal", truncated: "max_output_tokens", refused: "refusal", sw, statusCode, inputTokens, outputTokens)! with
                            {
                                UsageThoughtsTokens = reasoningTokens
                            };
                        }
                        if (partType is "output_text" or "text" && StringProperty(part, "text") is { } partText)
                            sb.Append(partText);
                    }
                }
            }
        }

        if (sb.Length == 0 && StringProperty(root, "output_text") is { Length: > 0 } topText)
            sb.Append(topText);

        if (sb.Length == 0)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse,
                "ASSISTANT-MALFORMED-RESPONSE", "OpenAI Responses output contained no message text.") with
            {
                UsageInputTokens = inputTokens,
                UsageOutputTokens = outputTokens,
                UsageThoughtsTokens = reasoningTokens
            };
        }

        return new LlmTransportResponse(
            Succeeded: true,
            RawText: sb.ToString(),
            UsageInputTokens: inputTokens,
            UsageOutputTokens: outputTokens,
            DurationMs: sw.ElapsedMilliseconds,
            HttpStatusCode: statusCode,
            ErrorKind: AssistantTransportErrorKind.None,
            ErrorCode: null,
            ErrorMessage: null,
            UsageThoughtsTokens: reasoningTokens);
    }

    private static bool InvalidXaiKey(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, StrictResponse);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            string? err = StringProperty(root, "error");
            if (err is null && root.TryGetProperty("error", out var errObj) && errObj.ValueKind == JsonValueKind.Object)
                err = StringProperty(errObj, "message");
            return err is not null &&
                (err.Contains("Incorrect API key", StringComparison.OrdinalIgnoreCase) ||
                 err.Contains("Invalid API key", StringComparison.OrdinalIgnoreCase));
        }
        catch (JsonException) { return false; }
    }

    private static LlmTransportResponse ParseXaiGrok(JsonElement root, int statusCode, Stopwatch sw)
    {
        if (!root.TryGetProperty("choices", out var choicesEl) ||
            choicesEl.ValueKind != JsonValueKind.Array ||
            choicesEl.GetArrayLength() == 0)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "xAI Grok response missing choices.");
        }

        var firstChoice = choicesEl[0];
        if (firstChoice.ValueKind != JsonValueKind.Object || !firstChoice.TryGetProperty("message", out var msgEl) ||
            msgEl.ValueKind != JsonValueKind.Object ||
            !msgEl.TryGetProperty("content", out var contentEl) ||
            contentEl.ValueKind != JsonValueKind.String)
        {
            return Error(sw, statusCode, AssistantTransportErrorKind.MalformedResponse, "ASSISTANT-MALFORMED-RESPONSE", "xAI Grok response missing choices[0].message.content.");
        }

        int? promptTokens = null;
        int? completionTokens = null;
        int? reasoningTokens = null;
        if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
        {
            if (usageEl.TryGetProperty("prompt_tokens", out var inEl) && inEl.ValueKind == JsonValueKind.Number && inEl.TryGetInt32(out int inVal) && inVal >= 0)
                promptTokens = inVal;
            if (usageEl.TryGetProperty("completion_tokens", out var outEl) && outEl.ValueKind == JsonValueKind.Number && outEl.TryGetInt32(out int outVal) && outVal >= 0)
                completionTokens = outVal;
            if (usageEl.TryGetProperty("completion_tokens_details", out var detailsEl) && detailsEl.ValueKind == JsonValueKind.Object &&
                detailsEl.TryGetProperty("reasoning_tokens", out var reasonEl) && reasonEl.ValueKind == JsonValueKind.Number &&
                reasonEl.TryGetInt32(out int rVal) && rVal >= 0)
            {
                reasoningTokens = rVal;
            }
        }

        if (IncompleteReply(StringProperty(firstChoice, "finish_reason"), truncated: "length", refused: "content_filter", sw, statusCode, promptTokens, completionTokens) is { } incomplete)
            return incomplete with { UsageThoughtsTokens = reasoningTokens };

        return new LlmTransportResponse(
            Succeeded: true,
            RawText: contentEl.GetString() ?? "",
            UsageInputTokens: promptTokens,
            UsageOutputTokens: completionTokens,
            DurationMs: sw.ElapsedMilliseconds,
            HttpStatusCode: statusCode,
            ErrorKind: AssistantTransportErrorKind.None,
            ErrorCode: null,
            ErrorMessage: null,
            UsageThoughtsTokens: reasoningTokens);
    }

    private static bool InvalidGoogleKey(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, StrictResponse);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.Object && error.TryGetProperty("details", out var details) &&
                details.ValueKind == JsonValueKind.Array && details.EnumerateArray().Any(d =>
                    d.ValueKind == JsonValueKind.Object && StringProperty(d, "reason") == "API_KEY_INVALID");
        }
        catch (JsonException) { return false; }
    }

    private static LlmTransportResponse ParseGemini(JsonElement root, int status, Stopwatch sw)
    {
        root.TryGetProperty("usageMetadata", out var usage);
        int? Count(string name) => usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty(name, out var n) &&
            n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out int value) && value >= 0 ? value : null;
        int? input = Count("promptTokenCount"), output = Count("candidatesTokenCount"), thoughts = Count("thoughtsTokenCount");
        LlmTransportResponse Malformed() => Error(sw, status, AssistantTransportErrorKind.MalformedResponse,
            "ASSISTANT-MALFORMED-RESPONSE", "Expected one Gemini text answer.") with
            { UsageInputTokens = input, UsageOutputTokens = output, UsageThoughtsTokens = thoughts };
        LlmTransportResponse Incomplete(string reason) =>
            IncompleteReply(reason, "MAX_TOKENS", reason, sw, status, input, output)! with { UsageThoughtsTokens = thoughts };

        if (root.TryGetProperty("promptFeedback", out var feedback) && feedback.ValueKind == JsonValueKind.Object &&
            StringProperty(feedback, "blockReason") is { Length: > 0 } block) return Incomplete(block);
        if (!root.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() != 1 || candidates[0].ValueKind != JsonValueKind.Object) return Malformed();
        var candidate = candidates[0];
        if (StringProperty(candidate, "finishReason") is not { Length: > 0 } finish) return Malformed();
        if (finish != "STOP") return Incomplete(finish);
        if (!candidate.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object ||
            !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array ||
            parts.GetArrayLength() != 1 || parts[0].ValueKind != JsonValueKind.Object ||
            parts[0].EnumerateObject().Any(p => p.Name is not ("text" or "thoughtSignature")) ||
            StringProperty(parts[0], "text") is not { } text || string.IsNullOrWhiteSpace(text)) return Malformed();
        return new(true, text, input, output, sw.ElapsedMilliseconds, status, AssistantTransportErrorKind.None,
            null, null, UsageThoughtsTokens: thoughts);
    }

    /// <summary>The provider's <c>retry-after</c> in whole seconds (a delta, or a date less <paramref name="now"/>), or null when absent.</summary>
    internal static int? RetryAfterSeconds(HttpResponseMessage response, DateTimeOffset now) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => (int)Math.Clamp(Math.Ceiling(delta.TotalSeconds), 1, 60),
        { Date: { } date } => (int)Math.Clamp(Math.Ceiling((date - now).TotalSeconds), 1, 60),
        _ => null
    };

    private static string ScrubAndBoundSnippet(string responseText, string activeApiKey)
    {
        string scrubbed = ScrubSecrets(responseText, activeApiKey)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
        if (scrubbed.Length > MaxErrorSnippetChars)
            scrubbed = scrubbed[..MaxErrorSnippetChars] + "...";
        return string.IsNullOrEmpty(scrubbed) ? "No details returned." : scrubbed;
    }

    private static LlmTransportResponse Error(
        Stopwatch sw,
        int? statusCode,
        AssistantTransportErrorKind kind,
        string code,
        string message) => new(
            Succeeded: false,
            RawText: null,
            UsageInputTokens: null,
            UsageOutputTokens: null,
            DurationMs: sw.ElapsedMilliseconds,
            HttpStatusCode: statusCode,
            ErrorKind: kind,
            ErrorCode: code,
            ErrorMessage: message);

    private static string? StringProperty(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    /// <summary>
    /// A reply cut off at the token limit or refused by the model is not a reply to validate: it may not match the contract,
    /// so it becomes a typed error that keeps the usage (the call was billed). Provider-specific reason strings.
    /// </summary>
    private static LlmTransportResponse? IncompleteReply(
        string? reason, string truncated, string refused, Stopwatch sw, int statusCode, int? usageIn, int? usageOut)
    {
        (string Code, string Message)? error =
            string.Equals(reason, truncated, StringComparison.Ordinal)
                ? ("ASSISTANT-RESPONSE-TRUNCATED", "The model reply was cut off at the per-request token limit. Raise the limit in Assistant settings and retry.")
            : string.Equals(reason, refused, StringComparison.Ordinal)
                ? ("ASSISTANT-MODEL-REFUSED", "The model declined to answer this request. Manual workflow is unaffected.")
            : null;
        return error is { } e
            ? new LlmTransportResponse(
                Succeeded: false,
                RawText: null,
                UsageInputTokens: usageIn,
                UsageOutputTokens: usageOut,
                DurationMs: sw.ElapsedMilliseconds,
                HttpStatusCode: statusCode,
                ErrorKind: AssistantTransportErrorKind.IncompleteResponse,
                ErrorCode: e.Code,
                ErrorMessage: e.Message)
            : null;
    }
}
