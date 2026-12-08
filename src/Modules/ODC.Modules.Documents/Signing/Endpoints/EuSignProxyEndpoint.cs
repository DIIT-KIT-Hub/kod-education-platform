using System.Buffers;
using System.Buffers.Text;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Signing.Endpoints;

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
/// the server's own networks whatever a name resolves to (<see cref="PublicAddresses"/>).
/// </remarks>
internal static partial class EuSignProxyEndpoint
{
    /// <summary>
    /// The route of the relay.
    /// </summary>
    public const string Route = "/api/v1/eusign/proxy";

    /// <summary>
    /// The named HTTP client.
    /// </summary>
    public const string HttpClientName = "eusign";

    /// <summary>
    /// The rate limiting policy.
    /// </summary>
    public const string RateLimitPolicy = "eusign-proxy";

    /// <summary>
    /// The content type of Base64 payloads.
    /// </summary>
    private const string Base64ContentType = "X-user/base64-data";

    /// <summary>
    /// Maximum Base64 request body length.
    /// </summary>
    private const int MaxRequestLength = 10_000_000;

    /// <summary>
    /// Maximum upstream response size.
    /// </summary>
    private const int MaxResponseSize = 20_000_000;

    /// <summary>
    /// The bytes encoded and sent at a time (a multiple of three, so only the last block is padded). The first block is
    /// read before the answer's status is chosen, so an upstream that fails at once still answers 502 / 504.
    /// </summary>
    private const int BlockSize = 48 * 1024;

    /// <summary>
    /// The most Base64 text a decoding step may leave for the next one: an incomplete quartet and the last whole one
    /// (it may hold the padding, valid only once the message ends), with the line breaks around them.
    /// </summary>
    private const int MaxCarriedText = 256;

    /// <summary>
    /// The name of the log category (the endpoint is a static class, which cannot be a type argument of a logger).
    /// </summary>
    private const string LogCategory = "ODC.Modules.Documents.Signing.EuSignProxy";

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
    }

    /// <param name="endpoints">The endpoint route builder.</param>
    extension(IEndpointRouteBuilder endpoints)
    {
        /// <summary>
        /// Maps the relay endpoint (authenticated users only, rate limited; the antiforgery token is checked by the handler
        /// for every method, the library also reads through GET).
        /// </summary>
        /// <returns>The endpoint convention builder.</returns>
        public RouteHandlerBuilder MapEuSignProxy()
            => endpoints.MapMethods(Route, [HttpMethods.Get, HttpMethods.Post], HandleAsync)
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicy)
                .DisableAntiforgery()
                .WithTags("Signing")
                .ExcludeFromDescription();
    }

    /// <summary>
    /// Relays one request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="clientFactory">The HTTP client factory.</param>
    /// <param name="options">The signing options.</param>
    /// <param name="trustList">The current trust list (servers of the listed providers are allowed).</param>
    /// <param name="antiforgery">Checks the antiforgery token.</param>
    /// <param name="loggerFactory">Makes the logger of the relay's own category.</param>
    /// <returns>The relay result.</returns>
    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IHttpClientFactory clientFactory,
        IOptions<SigningOptions> options,
        TrustListStore trustList,
        IAntiforgery antiforgery,
        ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(LogCategory);
        var cancellationToken = context.RequestAborted;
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

        // Destinations: servers of the providers in the current trust list plus the configured extra hosts, by name and
        // on the configured ports (the list is downloaded from outside: its ports and addresses are not trusted).
        var settings = options.Value;
        var list = trustList.Current;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !(list.ContainsHost(uri.IdnHost) || settings.AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase))
            || uri.HostNameType != UriHostNameType.Dns
            || !uri.IdnHost.Contains('.', StringComparison.Ordinal)
            || !settings.AllowedPorts.Contains(uri.Port))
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

        using var request = new HttpRequestMessage(HttpMethods.IsPost(context.Request.Method) ? HttpMethod.Post : HttpMethod.Get, uri);
        if (request.Method == HttpMethod.Post)
        {
            if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var sent) || !string.Equals(sent.MediaType, Base64ContentType, StringComparison.OrdinalIgnoreCase))
            {
                return TypedResults.BadRequest();
            }

            if (context.Request.ContentLength > MaxRequestLength)
            {
                return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            var body = new ArrayBufferWriter<byte>();
            switch (await DecodeBase64Async(context.Request.Body, body, MaxRequestLength, cancellationToken))
            {
                case Base64Result.TooLarge:
                    return TypedResults.StatusCode(StatusCodes.Status413PayloadTooLarge);
                case Base64Result.Invalid:
                    return TypedResults.BadRequest();
            }

            request.Content = new ReadOnlyMemoryContent(body.WrittenMemory);
            if (contentType.Length > 0)
            {
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            }
        }

        try
        {
            using var response = await clientFactory.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogUpstreamFailed(logger, uri.Host, (int)response.StatusCode);
                return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
            }

            if (response.Content.Headers.ContentLength > MaxResponseSize)
            {
                LogUpstreamTooLarge(logger, uri.Host);
                return TypedResults.StatusCode(StatusCodes.Status502BadGateway);
            }

            return await RelayAnswerAsync(context, await response.Content.ReadAsStreamAsync(cancellationToken), uri.Host, logger, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUpstreamUnavailable(logger, uri.Host, exception);
            return TypedResults.StatusCode(StatusCodes.Status504GatewayTimeout);
        }
    }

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
    /// Writes the upstream answer as Base64 text while it is read, one block at a time: nothing of it is held beyond the
    /// block, and no string of it is made. The first block is read before the status is set, so an upstream that fails
    /// at once is still a gateway error; past it the answer is under way, and one that outgrows the limit (it has no
    /// declared length) ends the connection, which the browser sees as a failed request, never as a shorter message.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="upstream">The upstream answer's body.</param>
    /// <param name="host">The CA host, for the log.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result (already written when the answer was sent).</returns>
    private static async Task<IResult> RelayAnswerAsync(HttpContext context, Stream upstream, string host, ILogger logger, CancellationToken cancellationToken)
    {
        var block = ArrayPool<byte>.Shared.Rent(BlockSize);
        var encoded = ArrayPool<byte>.Shared.Rent(Base64.GetMaxEncodedToUtf8Length(BlockSize));
        try
        {
            var total = 0;
            var read = await upstream.ReadAtLeastAsync(block.AsMemory(0, BlockSize), BlockSize, throwOnEndOfStream: false, cancellationToken);
            context.Response.ContentType = Base64ContentType;
            while (true)
            {
                total += read;
                if (total > MaxResponseSize)
                {
                    LogUpstreamTooLarge(logger, host);
                    context.Abort();
                    return Results.Empty;
                }

                var last = read < BlockSize;
                Base64.EncodeToUtf8(block.AsSpan(0, read), encoded, out _, out var written, isFinalBlock: true);
                await context.Response.Body.WriteAsync(encoded.AsMemory(0, written), cancellationToken);
                if (last)
                {
                    return Results.Empty;
                }

                read = await upstream.ReadAtLeastAsync(block.AsMemory(0, BlockSize), BlockSize, throwOnEndOfStream: false, cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(block);
            ArrayPool<byte>.Shared.Return(encoded);
        }
    }

    /// <summary>
    /// Decodes Base64 text from a stream into a buffer while it is read: no text of the whole message and no second copy
    /// are made (whitespace is skipped, anything else outside the alphabet is refused).
    /// </summary>
    /// <param name="stream">The text.</param>
    /// <param name="output">Receives the bytes.</param>
    /// <param name="maxLength">The longest text allowed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it went.</returns>
    private static async Task<Base64Result> DecodeBase64Async(Stream stream, ArrayBufferWriter<byte> output, int maxLength, CancellationToken cancellationToken)
    {
        var chunk = ArrayPool<byte>.Shared.Rent(BlockSize + MaxCarriedText);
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
                var status = Base64.DecodeFromUtf8(chunk.AsSpan(0, take), output.GetSpan(Base64.GetMaxDecodedFromUtf8Length(take)), out var consumed, out var written, final);
                output.Advance(written);
                if (status is OperationStatus.InvalidData || (final && status is not OperationStatus.Done))
                {
                    return Base64Result.Invalid;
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
    [LoggerMessage(Level = LogLevel.Warning, Message = "CA server {Host} is unavailable")]
    private static partial void LogUpstreamUnavailable(ILogger logger, string host, Exception exception);
}
