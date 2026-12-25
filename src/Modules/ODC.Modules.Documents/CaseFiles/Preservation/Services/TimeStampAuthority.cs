using System.Formats.Asn1;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Net;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// Asks the configured authority for a time-stamp (RFC 3161 over HTTP) and verifies the answer itself: the digest, the nonce,
/// the signature and the authority. Only a digest leaves the server. The host is one the signing may contact, reached at a
/// public address alone, without a proxy or redirects, within a deadline and <see cref="MaxAnswerSize"/>.
/// </summary>
/// <param name="clients">Makes the HTTP client.</param>
/// <param name="trustList">The current trust list.</param>
/// <param name="trust">Whether the authority is trusted.</param>
/// <param name="signing">The hosts and ports the signing may contact.</param>
/// <param name="options">The address and the deadline.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class TimeStampAuthority(
    IHttpClientFactory clients,
    TrustListStore trustList,
    TimeStampTrust trust,
    IOptions<SigningOptions> signing,
    IOptions<PreservationOptions> options,
    ILogger<TimeStampAuthority> logger)
{
    /// <summary>
    /// The named HTTP client.
    /// </summary>
    public const string HttpClientName = "evidence-time-stamps";

    /// <summary>
    /// The largest answer read, in bytes: a token with its certificates takes a few kilobytes.
    /// </summary>
    public const int MaxAnswerSize = 64 * 1024;

    /// <summary>
    /// The content type of a request.
    /// </summary>
    private const string QueryType = "application/timestamp-query";

    /// <summary>
    /// The length of the nonce, in bytes.
    /// </summary>
    private const int NonceSize = 16;

    /// <summary>
    /// Has a digest stamped.
    /// </summary>
    /// <param name="digest">The digest's algorithm.</param>
    /// <param name="imprint">The digest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The verified token, or why there is none.</returns>
    public async Task<TimeStampAnswer> StampAsync(EvidenceDigest digest, byte[] imprint, CancellationToken cancellationToken)
    {
        if (PreservationSettings.AddressOf(options.Value) is not { } address || !MayContact(address))
        {
            LogNotAllowed(logger, PreservationSettings.AddressOf(options.Value)?.Host ?? "-");
            return TimeStampAnswer.Refused(EvidenceFailure.AuthorityNotAllowed);
        }

        var nonce = NewNonce();
        var oid = EvidenceDigests.OidOf(digest);
        var query = Rfc3161TimestampRequest.CreateFromHash(imprint, new Oid(oid), requestedPolicyId: null, nonce, requestSignerCertificates: true).Encode();
        var (answer, failure) = await AskAsync(address, query, cancellationToken);
        if (answer is null)
        {
            return TimeStampAnswer.Refused(failure);
        }

        if (!TryReadToken(answer, out var token))
        {
            LogAnswerRefused(logger, address.Host, EvidenceFailure.StampInvalid);
            return TimeStampAnswer.Refused(EvidenceFailure.StampInvalid);
        }

        if (token is null)
        {
            LogAnswerRefused(logger, address.Host, EvidenceFailure.AuthorityRefused);
            return TimeStampAnswer.Refused(EvidenceFailure.AuthorityRefused);
        }

        // The nonce shows that the token answers this very request, so an old token sent again stamps nothing.
        var stamp = TimeStampTokens.NonceOf(token) is { } repeated && repeated.Span.SequenceEqual(nonce) ? TimeStampTokens.VerifyImprint(token, oid, imprint) : null;
        if (stamp is null)
        {
            LogAnswerRefused(logger, address.Host, EvidenceFailure.StampInvalid);
            return TimeStampAnswer.Refused(EvidenceFailure.StampInvalid);
        }

        var result = await trust.CheckAsync(token, stamp, cancellationToken);
        if (result == CertificateTrustResult.Trusted)
        {
            return new TimeStampAnswer(token, stamp, null);
        }

        var untrusted = result == CertificateTrustResult.RevocationUnknown ? EvidenceFailure.StatusUnknown : EvidenceFailure.AuthorityUntrusted;
        LogAnswerRefused(logger, address.Host, untrusted);
        return TimeStampAnswer.Refused(untrusted);
    }

    /// <summary>
    /// Reads an answer (<c>TimeStampResp</c>, RFC 3161 §2.4.2).
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="token">The token, or <see langword="null"/> when the authority refused the request.</param>
    /// <returns>Whether it is an answer whose token, if any, an evidence record can hold.</returns>
    internal static bool TryReadToken(byte[] answer, out byte[]? token)
    {
        token = null;
        try
        {
            var response = new AsnReader(answer, AsnEncodingRules.BER).ReadSequence();
            if (!response.ReadSequence().TryReadInt32(out var status))
            {
                return false;
            }

            // Granted, or granted with modifications; everything else is a refusal.
            if (status is not (0 or 1))
            {
                return true;
            }

            if (!response.HasData)
            {
                return false;
            }

            var encoded = response.ReadEncodedValue().ToArray();
            _ = new AsnReader(encoded, AsnEncodingRules.DER).ReadSequence();
            token = encoded;
            return true;
        }
        catch (AsnContentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes a nonce whose encoding as a positive integer is its very bytes.
    /// </summary>
    /// <returns>The nonce.</returns>
    private static byte[] NewNonce()
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        nonce[0] = (byte)((nonce[0] & 0x3F) | 0x40);
        return nonce;
    }

    /// <summary>
    /// Reads an answer of at most <see cref="MaxAnswerSize"/>.
    /// </summary>
    /// <param name="content">The body.</param>
    /// <param name="cancellationToken">The deadline.</param>
    /// <returns>The bytes, or <see langword="null"/> when there are more.</returns>
    private static async Task<byte[]?> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var source = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxAnswerSize + 1];
        var length = await source.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return length > MaxAnswerSize ? null : buffer[..length];
    }

    /// <summary>
    /// Logs an address the cabinet may not contact.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The time-stamping authority {Host} is not one the cabinet may contact: it must be in the trust list or Signing:AllowedHosts, on an allowed port and a public address")]
    private static partial void LogNotAllowed(ILogger logger, string host);

    /// <summary>
    /// Logs an authority that does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The time-stamping authority {Host} does not answer")]
    private static partial void LogUnavailable(ILogger logger, string host, Exception exception);

    /// <summary>
    /// Logs an answer with an error status.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host.</param>
    /// <param name="status">The HTTP status.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The time-stamping authority {Host} answered {Status}")]
    private static partial void LogStatus(ILogger logger, string host, int status);

    /// <summary>
    /// Logs an answer that gives no token to keep.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host.</param>
    /// <param name="failure">The reason.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The answer of the time-stamping authority {Host} is not kept: {Failure}")]
    private static partial void LogAnswerRefused(ILogger logger, string host, EvidenceFailure failure);

    /// <summary>
    /// Whether the cabinet may contact the authority: the rule of the signing relay.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it may.</returns>
    private bool MayContact(Uri address)
        => signing.Value.IsAllowedPort(address.Port) && (signing.Value.IsAllowedHost(address.IdnHost) || trustList.Current.ContainsHost(address.IdnHost));

    /// <summary>
    /// Sends a request.
    /// </summary>
    /// <param name="address">The authority.</param>
    /// <param name="query">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer, or why there is none.</returns>
    private async Task<(byte[]? Answer, EvidenceFailure Failure)> AskAsync(Uri address, byte[] query, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent(query) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(QueryType);
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                LogStatus(logger, address.Host, (int)response.StatusCode);
                var isPassing = response.StatusCode is >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests;
                return (null, isPassing ? EvidenceFailure.AuthorityUnavailable : EvidenceFailure.AuthorityRefused);
            }

            if (await ReadAsync(response.Content, deadline.Token) is { } answer)
            {
                return (answer, default);
            }

            LogAnswerRefused(logger, address.Host, EvidenceFailure.StampInvalid);
            return (null, EvidenceFailure.StampInvalid);
        }
        catch (Exception exception) when (exception is AddressRefusedException || exception.InnerException is AddressRefusedException)
        {
            LogNotAllowed(logger, address.Host);
            return (null, EvidenceFailure.AuthorityNotAllowed);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(logger, address.Host, exception);
            return (null, EvidenceFailure.AuthorityUnavailable);
        }
    }
}
