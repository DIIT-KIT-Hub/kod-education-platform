using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// Asks the authentication server. A renewal is asked twice at most, and only when no answer came (a refused or broken
/// connection, a timeout): the first may have rotated the token with its answer lost, and the second, sent within the reuse
/// interval by the same browser, gets the successor it made. An answer that is no renewal is never asked again. While the
/// server gives no answer at all, the next requests are told so at once for <see cref="Pause"/> instead of waiting each: at
/// once after a connection that failed, and after a renewal that only took too long once those of <see cref="SlowSignIns"/>
/// sign-ins did so in a row — one alone may wait for a database of its person, not for the server (review R1-E03).
/// </summary>
/// <remarks>
/// Neither a log line nor an exception holds a token: the messages are never written out, only their status.
/// </remarks>
/// <param name="clients">Makes the client of the server (<see cref="AuthServerHandler"/>).</param>
/// <param name="options">The settings.</param>
/// <param name="throttle">Keeps a server that is down from filling the log.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class AuthServerClient(
    IHttpClientFactory clients,
    IOptions<AuthServerOptions> options,
    LogThrottle throttle,
    TimeProvider timeProvider,
    ILogger<AuthServerClient> logger)
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "auth-server";

    /// <summary>
    /// How many times a renewal is asked for.
    /// </summary>
    private const int MaxAttempts = 2;

    /// <summary>
    /// How many different sign-ins in a row have to take too long before the server itself is taken for silent.
    /// </summary>
    private const int SlowSignIns = 3;

    /// <summary>
    /// The kind of the log lines of a server that gave no answer.
    /// </summary>
    private const string Unanswered = "auth-server-unanswered";

    /// <summary>
    /// The kind of the log lines of answers that are none.
    /// </summary>
    private const string Unexpected = "auth-server-unexpected";

    /// <summary>
    /// How long nobody is asked after the server gave no answer.
    /// </summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Guards <see cref="_failedAt"/> and <see cref="_slow"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The sign-ins whose renewals took too long since the server last answered, <see cref="SlowSignIns"/> at most.
    /// </summary>
    private readonly HashSet<Guid> _slow = [];

    /// <summary>
    /// The timestamp of the last call that showed the server silent, or <see langword="null"/> since one was answered.
    /// </summary>
    private long? _failedAt;

    /// <summary>
    /// Asks for the renewal of a sign-in.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token of the browser's request.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="SignInUnavailableException">There is none.</exception>
    public async Task<RenewalResponse> RenewAsync(RenewalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsPaused())
        {
            throw new SignInUnavailableException("The authentication server gave no answer a moment ago.");
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(request, BackChannelJson.Options);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var (status, content) = await SendAsync(HttpMethod.Post, BackChannelRoutes.Renewals, body, cancellationToken);
                NoteAnswer();
                return Read<RenewalResponse>(status, content) ?? throw new SignInUnavailableException("The authentication server gave an answer that is no renewal.");
            }
            catch (Exception exception) when (IsFailure(exception))
            {
                // The browser that went away says nothing about the server.
                cancellationToken.ThrowIfCancellationRequested();
                if (attempt < MaxAttempts)
                {
                    continue;
                }

                NoteSilence(request, exception);
                if (throttle.Count(Unanswered) is { } count)
                {
                    LogUnanswered(count, exception);
                }

                throw new SignInUnavailableException("The authentication server gave no answer.", exception);
            }
        }
    }

    /// <summary>
    /// Asks how the server is.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, or <see langword="null"/> when there is none.</returns>
    public async Task<BackChannelHealth?> FindHealthAsync(CancellationToken cancellationToken)
    {
        try
        {
            var (status, content) = await SendAsync(HttpMethod.Get, BackChannelRoutes.Health, body: null, cancellationToken);
            return Read<BackChannelHealth>(status, content);
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>
    /// Whether an exception tells that the server cannot be reached or spoken with, also for want of its settings (a real
    /// start refuses those).
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsFailure(Exception exception)
        => exception is HttpRequestException or IOException or OperationCanceledException or AuthenticationException or CryptographicException or UnauthorizedAccessException or OptionsValidationException;

    /// <summary>
    /// Whether a call failed because its answer took too long, though the server was reached. A connection that was not made
    /// in time ends in a cancellation too, but one caused by a <see cref="TimeoutException"/>.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>Whether it did.</returns>
    private static bool IsSlow(Exception exception) => exception is OperationCanceledException { InnerException: not TimeoutException };

    /// <summary>
    /// Sends one request and reads its answer, within the time of one attempt.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="route">The address.</param>
    /// <param name="body">The body, if any.</param>
    /// <param name="cancellationToken">The cancellation token of the caller.</param>
    /// <returns>The status and the body, one byte longer than allowed at most.</returns>
    private async Task<(HttpStatusCode Status, ReadOnlyMemory<byte> Content)> SendAsync(HttpMethod method, string route, byte[]? body, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        using var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.Url), route))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (OdcTelemetry.CurrentTraceId() is { } trace)
        {
            request.Headers.Add(BackChannelRoutes.TraceHeader, trace);
        }

        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(BackChannelJson.MediaType);
        }

        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (response.StatusCode, ReadOnlyMemory<byte>.Empty);
        }

        var buffer = new byte[BackChannelJson.MaxLength + 1];
        await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, limit.Token);
        return (response.StatusCode, buffer.AsMemory(0, length));
    }

    /// <summary>
    /// Reads an answer.
    /// </summary>
    /// <typeparam name="T">Its contract.</typeparam>
    /// <param name="status">Its status.</param>
    /// <param name="content">Its body.</param>
    /// <returns>The answer, or <see langword="null"/> when it is none.</returns>
    private T? Read<T>(HttpStatusCode status, ReadOnlyMemory<byte> content)
        where T : class
    {
        if (status == HttpStatusCode.OK && content.Length <= BackChannelJson.MaxLength)
        {
            try
            {
                if (JsonSerializer.Deserialize<T>(content.Span, BackChannelJson.Options) is { } answer)
                {
                    return answer;
                }
            }
            catch (JsonException)
            {
                // Told below without the exception, whose message may quote the answer.
            }
        }

        if (throttle.Count(Unexpected) is { } count)
        {
            LogUnexpected((int)status, content.Length, count);
        }

        return null;
    }

    /// <summary>
    /// Whether the server gave no answer a moment ago.
    /// </summary>
    /// <returns>The result.</returns>
    private bool IsPaused()
    {
        lock (_gate)
        {
            return _failedAt is { } failedAt && timeProvider.GetElapsedTime(failedAt) < Pause;
        }
    }

    /// <summary>
    /// Remembers that the server answered. Any answer counts, also one that is no renewal: what fails for one sign-in must
    /// not keep the others waiting.
    /// </summary>
    private void NoteAnswer()
    {
        lock (_gate)
        {
            _failedAt = null;
            _slow.Clear();
        }
    }

    /// <summary>
    /// Remembers that no answer came, and lets nobody ask for a while when that shows the server itself silent.
    /// </summary>
    /// <param name="request">The renewal that was asked for.</param>
    /// <param name="exception">Why there is no answer.</param>
    private void NoteSilence(RenewalRequest request, Exception exception)
    {
        _ = RefreshToken.TryParse(request.RefreshToken, out var signInId, out _);
        lock (_gate)
        {
            if (IsSlow(exception) && _slow.Count < SlowSignIns)
            {
                _slow.Add(signInId);
                if (_slow.Count < SlowSignIns)
                {
                    return;
                }
            }

            _failedAt = timeProvider.GetTimestamp();
        }
    }

    /// <summary>
    /// Logs a server that gave no answer.
    /// </summary>
    /// <param name="count">The calls without an answer since the last line.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The authentication server (Authentication:Server:Url) gave no answer: sign-ins are not renewed and nobody is signed out; {Count} such calls since the last line")]
    private partial void LogUnanswered(int count, Exception exception);

    /// <summary>
    /// Logs an answer the contract does not know.
    /// </summary>
    /// <param name="status">Its status.</param>
    /// <param name="length">The length of its body.</param>
    /// <param name="count">Such answers since the last line.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The authentication server answered with the status {Status} and {Length} bytes that are no answer; {Count} such answers since the last line")]
    private partial void LogUnexpected(int status, int length, int count);
}
