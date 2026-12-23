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
    string? ResponseJsonSchema = null);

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
    string? PayloadSha256 = null);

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

        Uri targetUri = BuildTargetUri(endpoint.BaseUri, request.ProviderKind, request.ModelId);
        bool useOpenAiResponses = request.ProviderKind == AssistantProviderKind.OpenAiCompatible &&
            UsesOpenAiResponsesApi(endpoint.BaseUri);
        byte[] bodyBytes = BuildRequestBody(request, useOpenAiResponses);
        string hash = Convert.ToHexStringLower(SHA256.HashData(bodyBytes));
        if (reserve != null && !await reserve(hash, bodyBytes.Length, ct).ConfigureAwait(false))
            return Error(sw, null, AssistantTransportErrorKind.ProviderError, "ASSISTANT-DAILY-CAP", "Request credit unavailable.");
        var result = await PostAsync(request, targetUri, bodyBytes, sw, ct).ConfigureAwait(false);
        return result with { PayloadSha256 = hash };
    }

    private async Task<LlmTransportResponse> PostAsync(LlmTransportRequest request, Uri targetUri, byte[] bodyBytes,
        Stopwatch sw, CancellationToken ct)
    {
        using var httpReq = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Version = HttpVersion.Version11, VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        httpReq.Headers.ExpectContinue = false;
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
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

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
                return Error(
                    sw,
                    statusCode,
                    AssistantTransportErrorKind.ProviderError,
                    $"ASSISTANT-HTTP-{statusCode}",
                    $"Provider returned HTTP {statusCode}: {snippet}") with
                    { RetryAfterSeconds = statusCode >= 500 ? RetryAfterSeconds(response, DateTimeOffset.UtcNow) : null };
            }

            return ParseProviderResponse(request.ProviderKind, responseText, request.ApiKey, statusCode, sw);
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

    private static Uri BuildTargetUri(Uri baseUri, AssistantProviderKind providerKind, string modelId)
    {
        string suffix = providerKind switch
        {
            AssistantProviderKind.Anthropic => "/v1/messages",
            AssistantProviderKind.OpenAiCompatible => UsesOpenAiResponsesApi(baseUri) ? "/v1/responses" : "/v1/chat/completions",
            AssistantProviderKind.GoogleGemini => "/v1beta/models/" + Uri.EscapeDataString(modelId) + ":generateContent",
            AssistantProviderKind.XaiGrok => "/v1/chat/completions",
            _ => throw new ContractError(AssistantSettings.UnknownProviderCode)
        };
        string raw = baseUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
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

    /// <summary>True when <paramref name="modelId"/> is a listed id or its dated snapshot (e.g. claude-haiku-4-5-20251001).</summary>
    internal static int EffectiveTimeoutSeconds(int requestedSeconds) =>
        Math.Clamp(requestedSeconds, AssistantSettings.MinTimeoutSeconds, AssistantSettings.MaxTimeoutSeconds);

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

    private static byte[] BuildRequestBody(LlmTransportRequest request, bool useOpenAiResponses)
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
                    Parts(request.Payload.SystemPrompt);
                    writer.WriteEndObject();
                    writer.WriteStartArray("contents");
                    writer.WriteStartObject();
                    writer.WriteString("role", "user");
                    Parts(request.Payload.UserPrompt);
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
                    writer.WriteString("content", request.Payload.UserPrompt);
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
                        writer.WriteStartArray("input");
                        writer.WriteStartObject();
                        writer.WriteString("role", "developer");
                        writer.WriteString("content", developerPrompt);
                        writer.WriteEndObject();
                        writer.WriteStartObject();
                        writer.WriteString("role", "user");
                        writer.WriteString("content", request.Payload.UserPrompt);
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
                        writer.WriteString("content", request.Payload.UserPrompt);
                        writer.WriteEndObject();
                        writer.WriteEndArray();
                    }
                    break;
                case AssistantProviderKind.XaiGrok:
                {
                    string grokSystemPrompt = EnsureJsonKeywordForJsonObjectMode(
                        request.Payload.SystemPrompt, request.Payload.UserPrompt);
                    writer.WriteString("model", request.ModelId.Trim());
                    writer.WriteNumber("max_completion_tokens", request.PerRequestMaxTokens);
                    writer.WriteNumber("temperature", 0);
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
                    writer.WriteString("content", request.Payload.UserPrompt);
                    writer.WriteEndObject();
                    writer.WriteEndArray();
                    break;
                }
                default: throw new ContractError(AssistantSettings.UnknownProviderCode);
            }

            void Parts(string text)
            {
                writer.WriteStartArray("parts");
                writer.WriteStartObject();
                writer.WriteString("text", text);
                writer.WriteEndObject();
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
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
                    if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
                    {
                        if (usageEl.TryGetProperty("input_tokens", out var inEl) && inEl.ValueKind == JsonValueKind.Number && inEl.TryGetInt32(out int inVal))
                            inputTokens = inVal;
                        if (usageEl.TryGetProperty("output_tokens", out var outEl) && outEl.ValueKind == JsonValueKind.Number && outEl.TryGetInt32(out int outVal))
                            outputTokens = outVal;
                    }

                    if (IncompleteReply(StringProperty(root, "stop_reason"), truncated: "max_tokens", refused: "refusal", sw, statusCode, inputTokens, outputTokens) is { } incomplete)
                        return incomplete;

                    return new LlmTransportResponse(
                        Succeeded: true,
                        RawText: sb.ToString(),
                        UsageInputTokens: inputTokens,
                        UsageOutputTokens: outputTokens,
                        DurationMs: sw.ElapsedMilliseconds,
                        HttpStatusCode: statusCode,
                        ErrorKind: AssistantTransportErrorKind.None,
                        ErrorCode: null,
                        ErrorMessage: null);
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

    private static LlmTransportResponse ParseOpenAiResponses(JsonElement root, string activeApiKey, int statusCode, Stopwatch sw)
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

        string? status = StringProperty(root, "status");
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
                UsageThoughtsTokens = reasoningTokens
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
