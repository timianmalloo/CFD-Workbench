namespace CfdWorkbench.Azure;

/// <summary>The services of Azure that a burst run talks to. A transport knows their hosts; this library does not open a connection.</summary>
public enum AzureService { ResourceManager, Batch, Blob }

/// <summary>What a request does there. Before the act of a person only <see cref="Read"/> and <see cref="EndsCharge"/> may be sent (spec, before US-10).</summary>
public enum AzureEffect { Read, EndsCharge, Creates }

/// <param name="Path">The path and the query, below the host of the service.</param>
public sealed record AzureRequest(AzureService Service, string Method, string Path, AzureEffect Effect, ReadOnlyMemory<byte> Body = default);

public sealed class AzureResponse(int status, Stream body) : IDisposable
{
    public int Status { get; } = status;

    /// <summary>Read as it arrives. It can end early or fail in the middle.</summary>
    public Stream Body { get; } = body;

    public void Dispose() => Body.Dispose();
}

/// <summary>No answer came. Whether the request had its effect is not known.</summary>
public sealed class AzureNoAnswerException() : Exception("Azure gave no answer.");

/// <summary>A sign-in token. It lives in memory only: it does not print itself and no serializer sees its value.</summary>
public sealed class AzureToken(string value, DateTimeOffset expiresUtc)
{
    public DateTimeOffset ExpiresUtc { get; } = expiresUtc;

    /// <summary>For the header of one request.</summary>
    public string Reveal() => value;

    public override string ToString() => "(an Azure token)";
}

/// <summary>Gives a token for one service. In this round the only one is the fake of the tests.</summary>
public interface IAzureTokenSource
{
    ValueTask<AzureToken> GetAsync(AzureService service, CancellationToken ct);
}

/// <summary>Sends one request. In this round the only one is the fake of the tests: no shipped code reaches Azure.</summary>
public interface IAzureTransport
{
    /// <exception cref="AzureNoAnswerException">The connection was lost or the time ran out.</exception>
    Task<AzureResponse> SendAsync(AzureRequest request, AzureToken token, CancellationToken ct);
}
