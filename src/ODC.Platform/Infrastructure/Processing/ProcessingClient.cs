using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Processing.Core.Protocol;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// Sends a file to the processing service and takes its answer within a time and a size. It throws only when the caller
/// gives up: a service that is down, slow or answers something else is <see cref="ProcessingResult.Unavailable"/>, with the
/// cause in the log. It knows nothing of images or documents, so another kind of work is another address and another check
/// of the content — which is always the caller's, and never left out.
/// </summary>
/// <param name="clients">Makes the client of the service (<see cref="ProcessingHandler"/>).</param>
/// <param name="options">The settings.</param>
/// <param name="logger">The logger.</param>
public sealed partial class ProcessingClient(IHttpClientFactory clients, IOptions<ProcessingOptions> options, ILogger<ProcessingClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "processing";

    /// <summary>
    /// How long the readiness waits for the service.
    /// </summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Sends a file, within the usual time (<see cref="ProcessingOptions.TimeoutSeconds"/>).
    /// </summary>
    /// <param name="route">The address (<see cref="ProcessingRoutes"/>).</param>
    /// <param name="content">The file, at its start (owned by the caller). It is read as the service takes it.</param>
    /// <param name="length">Its length.</param>
    /// <param name="maxAnswer">The most bytes the answer may have.</param>
    /// <param name="headers">What the request says of the file (<see cref="ProcessingHeaders"/>).</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The answer.</returns>
    public Task<ProcessingAnswer> SendAsync(string route, Stream content, long length, long maxAnswer, IReadOnlyCollection<KeyValuePair<string, string>> headers, CancellationToken cancellationToken)
        => SendAsync(route, content, length, maxAnswer, headers, TimeSpan.FromSeconds(options.Value.TimeoutSeconds), cancellationToken);

    /// <summary>
    /// Sends a file for work nobody waits for, which may take longer than a request.
    /// </summary>
    /// <param name="route">The address (<see cref="ProcessingRoutes"/>).</param>
    /// <param name="content">The file, at its start (owned by the caller). It is read as the service takes it.</param>
    /// <param name="length">Its length.</param>
    /// <param name="maxAnswer">The most bytes the answer may have.</param>
    /// <param name="headers">What the request says of the file (<see cref="ProcessingHeaders"/>).</param>
    /// <param name="timeLimit">How long the whole exchange may take.</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The answer.</returns>
    public async Task<ProcessingAnswer> SendAsync(string route, Stream content, long length, long maxAnswer, IReadOnlyCollection<KeyValuePair<string, string>> headers, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(headers);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeLimit);
        using var upload = new ProcessingUpload(content, length);
        using var request = CreateRequest(HttpMethod.Post, route);
        request.Content = upload;
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return await ReadAsync(response.Content, maxAnswer, limit.Token);
            }

            var refusal = RefusalOf(response);
            if (refusal.Result == ProcessingResult.Unavailable)
            {
                LogUnexpected(route, (int)response.StatusCode);
            }

            return refusal;
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (upload.IsOfAnotherLength)
            {
                return new ProcessingAnswer(ProcessingResult.NotAnImage);
            }

            LogUnavailable(route, exception);
            return new ProcessingAnswer(ProcessingResult.Unavailable) { IsBroken = upload.IsWhole };
        }
    }

    /// <summary>
    /// Asks the service whether it answers.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public async Task<bool> IsAliveAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        using var request = CreateRequest(HttpMethod.Get, ProcessingRoutes.Health);
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <summary>
    /// Whether an exception tells that the service cannot be reached or spoken with.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsFailure(Exception exception)
        => exception is HttpRequestException or IOException or OperationCanceledException or AuthenticationException or CryptographicException or UnauthorizedAccessException;

    /// <summary>
    /// Reads why the service gave no result: the status and the header must agree.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The reason.</returns>
    private static ProcessingAnswer RefusalOf(HttpResponseMessage response)
    {
        var outcome = HeaderOf(response, ProcessingHeaders.Outcome);
        return (response.StatusCode, outcome) switch
        {
            (HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.NotAnImage) => new(ProcessingResult.NotAnImage),
            (HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.TooComplex) => new(ProcessingResult.TooComplex),
            (HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.Failed) => new(ProcessingResult.Failed),
            (HttpStatusCode.UnprocessableEntity, _) when TableRequest.RefusalOf(outcome) is not null
                => new(ProcessingResult.Refused) { Outcome = outcome, Cell = HeaderOf(response, ProcessingHeaders.Cell) },
            (HttpStatusCode.ServiceUnavailable, ProcessingOutcomes.Busy) => new(ProcessingResult.Busy),
            _ => new(ProcessingResult.Unavailable) { IsBroken = response.StatusCode == HttpStatusCode.InternalServerError },
        };
    }

    /// <summary>
    /// Reads a header of an answer.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="name">The name of the header.</param>
    /// <returns>Its value, or <see langword="null"/>.</returns>
    private static string? HeaderOf(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? string.Join(',', values) : null;

    /// <summary>
    /// Reads an answer whose length is declared and within the limit; no more is taken than declared.
    /// </summary>
    /// <param name="content">The body of the answer.</param>
    /// <param name="maxAnswer">The limit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    private async Task<ProcessingAnswer> ReadAsync(HttpContent content, long maxAnswer, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is not { } length || length <= 0 || length > maxAnswer)
        {
            LogWrongLength(content.Headers.ContentLength, maxAnswer);
            return new ProcessingAnswer(ProcessingResult.Unavailable);
        }

        var data = new byte[length];
        await using var body = await content.ReadAsStreamAsync(cancellationToken);
        await body.ReadExactlyAsync(data, cancellationToken);
        return new ProcessingAnswer(ProcessingResult.Done, data);
    }

    /// <summary>
    /// Begins a request: HTTP/2 and nothing less, with the trace of the work it belongs to.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="route">The address.</param>
    /// <returns>The request.</returns>
    private HttpRequestMessage CreateRequest(HttpMethod method, string route)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.Url), route))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (OdcTelemetry.CurrentTraceId() is { } trace)
        {
            request.Headers.Add(ProcessingHeaders.TraceId, trace);
        }

        return request;
    }

    /// <summary>
    /// Logs a service that cannot be reached.
    /// </summary>
    /// <param name="route">The address asked.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service (Processing:Url) did not answer {Route}")]
    private partial void LogUnavailable(string route, Exception exception);

    /// <summary>
    /// Logs an answer the protocol does not know.
    /// </summary>
    /// <param name="route">The address asked.</param>
    /// <param name="status">The status of the answer.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service answered {Route} with the unexpected status {Status}")]
    private partial void LogUnexpected(string route, int status);

    /// <summary>
    /// Logs an answer without a length or beyond the limit.
    /// </summary>
    /// <param name="length">The declared length.</param>
    /// <param name="limit">The most bytes accepted.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service answered with a body of {Length} bytes, which is not within 1 and {Limit}")]
    private partial void LogWrongLength(long? length, long limit);
}
