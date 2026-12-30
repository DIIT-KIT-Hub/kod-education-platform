using System.Buffers;
using System.Buffers.Text;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Net;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The HTTP relay required by the IIT EUSignCP-JS library to reach OCSP, TSP and CMP servers of qualified trust service
/// providers (browsers cannot call them directly because of CORS). Only public protocol messages pass through it:
/// certificate status requests, time-stamp requests (a hash) and certificate lookups. Private keys and passwords never do.
/// </summary>
/// <remarks>
/// Contract (defined by the library): <c>GET|POST {path}?address={absolute CA url}&amp;contentType={type}</c>;
/// POST bodies are Base64 text with <c>Content-Type: X-user/base64-data</c>; responses are Base64 text with status 200.
/// The signing worker adds the antiforgery token to every request (another site cannot make the browser use the relay),
/// destinations are the providers' named hosts on the configured ports only, and the connection refuses addresses of
/// the server's own networks whatever a name resolves to (<see cref="PublicAddresses"/>). One deadline
/// (<see cref="Timeout"/>, <c>Signing:ProxyTimeoutSeconds</c>) covers the whole exchange with the provider — the
/// connection, the headers and the body —, and the answer is read whole (at most <see cref="MaxResponseSize"/> bytes)
/// before anything is written to the browser, so a provider that stalls, breaks off or answers too much is always a
/// clean 502 / 504 (review R6-Q04: a body read without a deadline of its own held the request and a connection for as
/// long as the provider trickled it, and a failure after the first block tried to answer a status already sent). Since a
/// request and its answer are held in memory (up to some 30 MB), at most <see cref="SigningOptions.ProxyConcurrentRequests"/>
/// exchanges of the whole server are under way at once (<see cref="RelayLane"/>); a request that gets no turn within
/// <see cref="RelayLane.Wait"/> answers 503 <c>relay_busy</c> before anything leaves the server (review R3-X03). Its body
/// is read before it takes a turn, within <see cref="ReadTimeout"/> (else 408) and the memory all bodies share (else 503
/// <c>relay_busy</c>; review R4-Z01: a body trickled while holding a turn let a few accounts hold them all). One person
/// holds at most <see cref="SigningOptions.ProxyConcurrentRequestsPerPerson"/> places, from the reading of the body to the
/// end of the answer, and is refused at once beyond them; all people together hold at most
/// <see cref="SigningOptions.ProxyExtraRequests"/> turns beyond their first one each, so a few accounts never hold them
/// all;
/// the answer is written to the browser within <see cref="WriteTimeout"/> (else the connection is ended and the turn
/// given back) and an answer to a <c>GET</c> is at most <see cref="MaxGetResponseSize"/> bytes (review R4-Y02 = R3-Y01:
/// slow exchanges of one account held every turn).
/// </remarks>
internal static partial class EuSignRelay
{
    /// <summary>
    /// The largest body the server reads for the relay: a little more than <see cref="MaxRequestLength"/>, which the relay
    /// itself refuses with its own answer.
    /// </summary>
    public const long MaxBodyLength = MaxRequestLength + (1024 * 1024);

    /// <summary>
    /// The named HTTP client.
    /// </summary>
    public const string HttpClientName = "eusign";

    /// <summary>
    /// The name of the log category (the endpoint is a static class, which cannot be a type argument of a logger).
    /// </summary>
    public const string LogCategory = "ODC.Modules.Documents.Signing.EuSignProxy";

    /// <summary>
    /// The content type of Base64 payloads.
    /// </summary>
    private const string Base64ContentType = "X-user/base64-data";

    /// <summary>
    /// Maximum Base64 request body length.
    /// </summary>
    private const int MaxRequestLength = 10_000_000;

    /// <summary>
    /// The largest answer of a provider the relay passes on (OCSP, TSP and CMP answers are a few kilobytes): it is held
    /// whole in memory before it is sent.
    /// </summary>
    private const int MaxResponseSize = 20_000_000;

    /// <summary>
    /// The largest answer to a <c>GET</c> the relay passes on (review R4-Y02): the worker configures the library for
    /// OCSP, time stamps and CMP, which it sends as <c>POST</c>; a <c>GET</c> is a lookup of a certificate or a
    /// revocation list, kilobytes to a few megabytes. Half the <c>POST</c> limit halves what a lookup of a large file can
    /// hold of the server's memory while the browser reads it.
    /// </summary>
    private const int MaxGetResponseSize = 10_000_000;

    /// <summary>
    /// The shortest deadline of an exchange with a provider, in seconds, whatever <c>Signing:ProxyTimeoutSeconds</c> says.
    /// </summary>
    private const int MinTimeoutSeconds = 5;

    /// <summary>
    /// The longest deadline of an exchange with a provider, in seconds.
    /// </summary>
    private const int MaxTimeoutSeconds = 60;

    /// <summary>
    /// The bytes read, encoded and sent at a time (a multiple of three, so only the last block of the answer is padded).
    /// </summary>
    private const int BlockSize = 48 * 1024;

    /// <summary>
    /// The most Base64 text a decoding step may leave for the next one: an incomplete quartet and the last whole one
    /// (it may hold the padding, valid only once the message ends), with the line breaks around them.
    /// </summary>
    private const int MaxCarriedText = 256;

    /// <summary>
    /// Maximum length of the <c>address</c> parameter.
    /// </summary>
    private const int MaxAddressLength = 255;

    /// <summary>
    /// Content types accepted by CA servers.
    /// </summary>
    private static readonly HashSet<string> AllowedContentTypes =
        new([string.Empty, "application/timestamp-query", "application/ocsp-request", "application/json"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How reading a Base64 message ended.
    /// </summary>
    private enum Base64Result
    {
        /// <summary>The whole message was decoded.</summary>
        Done,

        /// <summary>The text is not Base64.</summary>
        Invalid,

        /// <summary>The text is longer than allowed.</summary>
        TooLarge,

        /// <summary>The memory the server keeps for bodies is taken.</summary>
        NoMemory,
    }

    /// <summary>
    /// The deadline of one exchange with a provider (<c>Signing:ProxyTimeoutSeconds</c>, between 5 and 60 seconds): the
    /// connection, the headers and the whole body. The relay's HTTP client takes it as its timeout too.
    /// </summary>
    /// <param name="settings">The signing settings.</param>
    /// <returns>The deadline.</returns>
    public static TimeSpan Timeout(SigningOptions settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TimeSpan.FromSeconds(Math.Clamp(settings.ProxyTimeoutSeconds, MinTimeoutSeconds, MaxTimeoutSeconds));
    }

    /// <summary>
    /// The deadline of reading a request's body from the browser (<c>Signing:ProxyReadTimeoutSeconds</c>, review R4-Z01).
    /// </summary>
    /// <param name="settings">The signing settings.</param>
    /// <returns>The deadline.</returns>
    public static TimeSpan ReadTimeout(SigningOptions settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TimeSpan.FromSeconds(settings.ProxyReadTimeoutSeconds);
    }

    /// <summary>
    /// The deadline of writing an answer to the browser (<c>Signing:ProxyWriteTimeoutSeconds</c>, review R4-Y02): a
    /// browser that reads slower gets its connection ended, and the exchange's turn is given back.
    /// </summary>
    /// <param name="settings">The signing settings.</param>
    /// <returns>The deadline.</returns>
    public static TimeSpan WriteTimeout(SigningOptions settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TimeSpan.FromSeconds(settings.ProxyWriteTimeoutSeconds);
    }

    /// <summary>
    /// The person a request of the relay counts for: the signed-in account, the invitation of somebody who signs without
    /// one, else the client's network (the endpoint requires either, so the network is only a fallback). The same key
    /// partitions the rate limit.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The key.</returns>
    public static string PersonOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return (context.User.UserId ?? context.User.ExternalInvitationId)?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress);
    }

    /// <summary>
    /// Relays one request of the signing library. The antiforgery token is checked here for every method: the library also
    /// reads through <c>GET</c>.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="clientFactory">The HTTP client factory.</param>
    /// <param name="options">The signing options.</param>
    /// <param name="trustList">The current trust list (servers of the listed providers are allowed).</param>
    /// <param name="antiforgery">Checks the antiforgery token.</param>
    /// <param name="lane">The server's lane of the exchanges held in memory.</param>
    /// <param name="logger">The logger of the relay's own category (<see cref="LogCategory"/>).</param>
    /// <param name="admit">Counts a request that passed the checks and tells whether it may be sent, or
    /// <see langword="null"/>: one that another site's page made, or of a wrong address, takes nothing from a common limit.</param>
    /// <returns>The relay result.</returns>
    internal static async Task<IResult> HandleAsync(
        HttpContext context,
        IHttpClientFactory clientFactory,
        IOptions<SigningOptions> options,
        TrustListStore trustList,
        IAntiforgery antiforgery,
        RelayLane lane,
        ILogger logger,
        Func<HttpContext, bool>? admit = null)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return TypedResults.BadRequest();
        }

        var address = context.Request.Query["address"].ToString();
        if (address.Length is 0 or > MaxAddressLength)
        {
            return TypedResults.BadRequest();
        }

        if (!address.Contains("://", StringComparison.Ordinal))
        {
            address = "http://" + address;
        }

        // Destinations: servers of the providers in the current trust list plus the known and the configured extra hosts,
        // by name and on the configured ports (the list is downloaded from outside: its ports and addresses are not
        // trusted).
        var settings = options.Value;
        var list = trustList.Current;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !(list.ContainsHost(uri.IdnHost) || settings.IsAllowedHost(uri.IdnHost))
            || uri.HostNameType != UriHostNameType.Dns
            || !uri.IdnHost.Contains('.', StringComparison.Ordinal)
            || !settings.IsAllowedPort(uri.Port))
        {
            LogRejected(logger, uri?.Host ?? "invalid");
            return TypedResults.BadRequest();
        }

        var contentType = context.Request.Query.TryGetValue("contentType", out var requested)
            ? requested.ToString()
            : InferContentType(uri.AbsolutePath);
        if (!AllowedContentTypes.Contains(contentType))
        {
            return TypedResults.BadRequest();
        }

        if (HttpMethods.IsPost(context.Request.Method))
        {
            if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var sent) || !string.Equals(sent.MediaType, Base64ContentType, StringComparison.OrdinalIgnoreCase))
            {
                return TypedResults.BadRequest();
            }

            if (context.Request.ContentLength > Math.Min(MaxRequestLength, lane.MaxRequest))
            {
                return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }
        }

        return admit?.Invoke(context) == false
            ? Busy()
            : await RelayAsync(context, uri, contentType, settings, clientFactory, lane, WriteTimeout(settings), logger);
    }

    /// <summary>
    /// Relays a request whose destination and content type were checked: reads its body, takes a turn of the lane, sends
    /// the body, reads the provider's whole answer within the exchange's deadline and writes it to the browser within the write deadline.
    /// </summary>
    /// <param name="context">The HTTP context (its method, body and user).</param>
    /// <param name="uri">The provider's address.</param>
    /// <param name="contentType">The content type to send (empty for none).</param>
    /// <param name="settings">The signing settings.</param>
    /// <param name="clientFactory">The HTTP client factory.</param>
    /// <param name="lane">The server's lane of the exchanges held in memory.</param>
    /// <param name="writeTimeout">The deadline of writing the answer.</param>
    /// <param name="logger">The relay's logger.</param>
    /// <returns>The relay result.</returns>
    internal static async Task<IResult> RelayAsync(
        HttpContext context,
        Uri uri,
        string contentType,
        SigningOptions settings,
        IHttpClientFactory clientFactory,
        RelayLane lane,
        TimeSpan writeTimeout,
        ILogger logger)
    {
        var cancellationToken = context.RequestAborted;
        using var request = new HttpRequestMessage(HttpMethods.IsPost(context.Request.Method) ? HttpMethod.Post : HttpMethod.Get, uri);

        // Review R4-Y02: one person holds at most their share of the lane, so slow exchanges of one account never keep
        // everyone else from signing; a request beyond it is refused at once, never queued. The place is given back, with
        // its turn and its memory, once the answer was written or its write deadline passed.
        using var place = lane.Join(PersonOf(context));
        if (place is null)
        {
            return Refuse(RelayRefusal.OverShare, settings, lane, logger);
        }

        if (request.Method == HttpMethod.Post)
        {
            // Review R4-Z01: the body is read before the request takes a turn, within a deadline of its own and the memory
            // all bodies share, so a browser that trickles it holds up nobody but its own person.
            var body = new RelayBody(place);
            request.Content = body;
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            reading.CancelAfter(ReadTimeout(settings));
            try
            {
                switch (await DecodeBase64Async(context.Request.Body, body, Math.Min(MaxRequestLength, lane.MaxRequest), reading.Token))
                {
                    case Base64Result.TooLarge:
                        return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
                    case Base64Result.Invalid:
                        return TypedResults.BadRequest();
                    case Base64Result.NoMemory:
                        return Refuse(RelayRefusal.Memory, settings, lane, logger);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Refuse(RelayRefusal.SlowBody, settings, lane, logger);
            }
            catch (BadHttpRequestException exception)
            {
                // The server's own limits of a request: its size (413), the least data rate (408).
                return exception.StatusCode == StatusCodes.Status408RequestTimeout
                    ? Refuse(RelayRefusal.SlowBody, settings, lane, logger)
                    : TypedResults.StatusCode(exception.StatusCode);
            }

            if (contentType.Length > 0)
            {
                body.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            }
        }

        // Review R3-X03: from here on the provider's answer is held in memory too, so the exchanges under way at once are
        // bounded for the whole server.
        if (!await place.EnterAsync(cancellationToken))
        {
            return Refuse(RelayRefusal.Busy, settings, lane, logger);
        }

        // One deadline for the whole exchange (review R6-Q04): the client's own timeout ends with the headers, and a body
        // read after them would wait as long as the provider kept trickling it.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout(settings));
        var limit = Math.Min(MaxAnswerOf(request.Method), lane.MaxAnswer);
        ArrayBufferWriter<byte>? answer;
        try
        {
            using var response = await clientFactory.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                LogUpstreamFailed(logger, uri.Host, (int)response.StatusCode);
                return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
            }

            if (response.Content.Headers.ContentLength > limit)
            {
                LogUpstreamTooLarge(logger, uri.Host);
                return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
            }

            await using var upstream = await response.Content.ReadAsStreamAsync(deadline.Token);
            answer = await ReadAnswerAsync(upstream, limit, deadline.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Nothing was written to the browser yet: the answer is read whole first.
            LogUpstreamUnavailable(logger, uri.Host, exception);
            return TypedResults.StatusCode(StatusCodes.Status504GatewayTimeout);
        }

        if (answer is null)
        {
            LogUpstreamTooLarge(logger, uri.Host);
            return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
        }

        // Review R4-Y02: the answer is written within a deadline of its own, so a browser that reads it slowly (Kestrel's
        // minimum data rate lets some 240 bytes a second through) holds the turn and the answer in memory no longer.
        using var writing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        writing.CancelAfter(writeTimeout);
        try
        {
            await WriteAnswerAsync(context, answer.WrittenMemory, writing.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The status went with the first block: the only answer left is to end the connection.
            LogWriteTimedOut(logger, uri.Host, writeTimeout);
            context.Abort();
        }

        return Results.Empty;
    }

    /// <summary>
    /// Refuses a request before anything left the server: 408 for a body sent too slowly, else 503 <c>relay_busy</c>. The
    /// log gets at most one line a minute of each kind, with the number of refusals since the line before
    /// (<see cref="RelayLane.CountRefusal"/>, review R4-Z04).
    /// </summary>
    /// <param name="refusal">Why.</param>
    /// <param name="settings">The signing settings.</param>
    /// <param name="lane">The lane.</param>
    /// <param name="logger">The relay's logger.</param>
    /// <returns>The answer.</returns>
    private static IResult Refuse(RelayRefusal refusal, SigningOptions settings, RelayLane lane, ILogger logger)
    {
        if (lane.CountRefusal(refusal) is { } count)
        {
            var (person, places) = lane.Busiest() ?? ("-", 0);
            switch (refusal)
            {
                case RelayRefusal.OverShare:
                    LogOverShare(logger, count, lane.Share, lane.ShareSetting);
                    break;
                case RelayRefusal.SlowBody:
                    LogSlowBody(logger, count, ReadTimeout(settings));
                    break;
                case RelayRefusal.Memory:
                    LogNoMemory(logger, count, lane.SizeSetting, person, places);
                    break;
                default:
                    LogBusy(logger, count, lane.SizeSetting, person, places);
                    break;
            }
        }

        return refusal == RelayRefusal.SlowBody
            ? TypedResults.StatusCode(StatusCodes.Status408RequestTimeout)
            : Busy();
    }

    /// <summary>
    /// The answer of a relay that cannot take the request now.
    /// </summary>
    /// <returns>The answer.</returns>
    private static ProblemHttpResult Busy()
        => new Error("relay_busy", Texts.T("Сервер зараз обробляє багато запитів підпису. Спробуйте ще раз за хвилину."), ErrorType.Unavailable).ToProblem();

    /// <summary>
    /// The largest answer of a provider the relay passes on for a method (review R4-Y02): an answer to a <c>POST</c>
    /// (OCSP, a time stamp, CMP) up to <see cref="MaxResponseSize"/>; one to a <c>GET</c> — a certificate or a revocation
    /// list the library looks up — up to <see cref="MaxGetResponseSize"/>.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The limit in bytes.</returns>
    private static int MaxAnswerOf(HttpMethod method) => method == HttpMethod.Post ? MaxResponseSize : MaxGetResponseSize;

    /// <summary>
    /// Infers the content type from well-known OCSP / TSP paths.
    /// </summary>
    /// <param name="path">The URL path.</param>
    /// <returns>The content type.</returns>
    private static string InferContentType(string path) => path.TrimEnd('/').ToLowerInvariant() switch
    {
        "/services/ocsp" or "/public/ocsp" or "/ocsp" or "/ocspsrv/ocsp" => "application/ocsp-request",
        "/services/tsp" or "/services/tsp/rsa" or "/services/tsp/ecdsa" or "/public/tsa" or "/public/tsp" or "/tsp" or "/tsphttpserver/tsp"
            => "application/timestamp-query",
        _ => string.Empty,
    };

    /// <summary>
    /// Reads a provider's whole answer, at most <paramref name="limit"/> bytes (an answer without a declared length is
    /// counted as it comes), within the exchange's deadline.
    /// </summary>
    /// <param name="upstream">The answer's body.</param>
    /// <param name="limit">The largest answer passed on.</param>
    /// <param name="cancellationToken">The exchange's deadline (and the browser's request).</param>
    /// <returns>The answer, or <see langword="null"/> when it is longer than the relay passes on.</returns>
    private static async Task<ArrayBufferWriter<byte>?> ReadAnswerAsync(Stream upstream, int limit, CancellationToken cancellationToken)
    {
        var answer = new ArrayBufferWriter<byte>(BlockSize);
        while (true)
        {
            var read = await upstream.ReadAsync(answer.GetMemory(BlockSize), cancellationToken);
            if (read == 0)
            {
                return answer;
            }

            answer.Advance(read);
            if (answer.WrittenCount > limit)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes an answer read whole as Base64 text with its length, one block at a time (no string of it is made). The
    /// status is chosen before the first byte goes: nothing that can still fail is left of the provider's side.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">The browser's request.</param>
    /// <returns>A task.</returns>
    private static async Task WriteAnswerAsync(HttpContext context, ReadOnlyMemory<byte> answer, CancellationToken cancellationToken)
    {
        context.Response.ContentType = Base64ContentType;
        context.Response.ContentLength = Base64.GetMaxEncodedToUtf8Length(answer.Length);
        var encoded = ArrayPool<byte>.Shared.Rent(Base64.GetMaxEncodedToUtf8Length(BlockSize));
        try
        {
            for (var offset = 0; offset < answer.Length; offset += BlockSize)
            {
                var block = answer.Span.Slice(offset, Math.Min(BlockSize, answer.Length - offset));
                Base64.EncodeToUtf8(block, encoded, out _, out var written, isFinalBlock: true);
                await context.Response.Body.WriteAsync(encoded.AsMemory(0, written), cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(encoded);
        }
    }

    /// <summary>
    /// Decodes Base64 text from a stream into a body while it is read: no text of the whole message and no second copy
    /// are made (whitespace is skipped, anything else outside the alphabet is refused).
    /// </summary>
    /// <param name="stream">The text.</param>
    /// <param name="output">Receives the bytes.</param>
    /// <param name="maxLength">The longest text allowed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it went.</returns>
    private static async Task<Base64Result> DecodeBase64Async(Stream stream, RelayBody output, int maxLength, CancellationToken cancellationToken)
    {
        var chunk = ArrayPool<byte>.Shared.Rent(BlockSize + MaxCarriedText);
        var decoded = ArrayPool<byte>.Shared.Rent(Base64.GetMaxDecodedFromUtf8Length(BlockSize + MaxCarriedText));
        try
        {
            var held = 0;
            long total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(chunk.AsMemory(held, BlockSize), cancellationToken);
                total += read;
                if (total > maxLength)
                {
                    return Base64Result.TooLarge;
                }

                var final = read == 0;
                var available = held + read;

                // Padding is valid only in a final block: before the end, the last quartet waits for the next step.
                var take = final ? available : BeforeLastQuartet(chunk.AsSpan(0, available));
                var status = Base64.DecodeFromUtf8(chunk.AsSpan(0, take), decoded, out var consumed, out var written, final);
                if (status is OperationStatus.InvalidData || (final && status is not OperationStatus.Done))
                {
                    return Base64Result.Invalid;
                }

                if (!output.TryAppend(decoded.AsSpan(0, written)))
                {
                    return Base64Result.NoMemory;
                }

                if (final)
                {
                    return Base64Result.Done;
                }

                held = available - consumed;
                if (held > MaxCarriedText)
                {
                    return Base64Result.Invalid;
                }

                chunk.AsSpan(consumed, held).CopyTo(chunk);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
            ArrayPool<byte>.Shared.Return(decoded);
        }
    }

    /// <summary>
    /// Finds where the last four Base64 characters of a text begin (whitespace is not counted), so a step that is not the
    /// last decodes no padding.
    /// </summary>
    /// <param name="text">The text read so far.</param>
    /// <returns>The length to decode now (zero when the text holds fewer than four characters).</returns>
    private static int BeforeLastQuartet(ReadOnlySpan<byte> text)
    {
        var characters = 0;
        for (var index = text.Length - 1; index >= 0; index--)
        {
            if (text[index] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') && ++characters == 4)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>
    /// Logs a rejected destination.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The requested host.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signing proxy rejected the destination host {Host}")]
    private static partial void LogRejected(ILogger logger, string host);

    /// <summary>
    /// Logs requests refused because the relay's lane had no turn for them (review R3-X03), naming who holds the
    /// most places (the account's identifier, never an address; review R4-Y02).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refusals since the last line of this kind.</param>
    /// <param name="setting">What sets the turns of the lane.</param>
    /// <param name="person">The account (or client network) holding the most places.</param>
    /// <param name="places">How many it holds.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signing proxy is busy: every turn stayed taken, or those beyond people's first ones ({Setting}); {Person} holds {Places} places; {Count} request(s) answered 503 relay_busy since the last such line")]
    private static partial void LogBusy(ILogger logger, int count, string setting, string person, int places);

    /// <summary>
    /// Logs requests refused because the bodies of the others hold all the memory kept for them (review R4-Z01).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refusals since the last line of this kind.</param>
    /// <param name="setting">What sets the memory of the lane.</param>
    /// <param name="person">The account (or client network) holding the most places.</param>
    /// <param name="places">How many it holds.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signing proxy is busy: large request bodies hold all the memory kept for them ({Setting}), {Person} holds {Places} places; {Count} request(s) answered 503 relay_busy since the last such line")]
    private static partial void LogNoMemory(ILogger logger, int count, string setting, string person, int places);

    /// <summary>
    /// Logs requests refused at once because their person already holds their share of the lane (review R4-Y02).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refusals since the last line of this kind.</param>
    /// <param name="share">The share.</param>
    /// <param name="setting">What sets it.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signing proxy refused {Count} request(s) since the last such line: the person already held {Share} places ({Setting}); they answered 503 relay_busy")]
    private static partial void LogOverShare(ILogger logger, int count, int share, string setting);

    /// <summary>
    /// Logs requests whose body the browser sent too slowly (review R4-Z01).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refusals since the last line of this kind.</param>
    /// <param name="deadline">The read deadline.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Signing proxy refused {Count} request(s) since the last such line: the browser did not send the body within {Deadline} (Signing:ProxyReadTimeoutSeconds); they answered 408")]
    private static partial void LogSlowBody(ILogger logger, int count, TimeSpan deadline);

    /// <summary>
    /// Logs an answer the browser did not read within the write deadline (review R4-Y02): the connection is ended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The CA host.</param>
    /// <param name="deadline">The write deadline.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The browser did not read the answer of CA server {Host} within {Deadline} (Signing:ProxyWriteTimeoutSeconds): the connection is ended")]
    private static partial void LogWriteTimedOut(ILogger logger, string host, TimeSpan deadline);

    /// <summary>
    /// Logs an upstream answer over the limit.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The CA host.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "CA server {Host} answered more than the relay passes")]
    private static partial void LogUpstreamTooLarge(ILogger logger, string host);

    /// <summary>
    /// Logs an upstream error status.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The CA host.</param>
    /// <param name="status">The status code.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "CA server {Host} answered {Status}")]
    private static partial void LogUpstreamFailed(ILogger logger, string host, int status);

    /// <summary>
    /// Logs an unreachable upstream.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The CA host.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "CA server {Host} is unavailable or did not answer in time")]
    private static partial void LogUpstreamUnavailable(ILogger logger, string host, Exception exception);
}
