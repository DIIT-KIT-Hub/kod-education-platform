using System.Globalization;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Processing.Core.Protocol;

namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// Asks the European validation service (protocol v1, services/validation/CLAUDE.md) and takes its answer within a time and a
/// size. It throws only when the caller gives up: a service that is down, slow or answers something else is
/// <see cref="EuropeanValidationResult.Unavailable"/>, with the cause in the log. Nothing it answers is believed unseen: the
/// form of every conclusion and of both reports is checked here.
/// </summary>
/// <param name="clients">Makes the client of the service.</param>
/// <param name="options">The settings.</param>
/// <param name="throttle">Keeps a failure that repeats from filling the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RemoteEuropeanValidator(
    IHttpClientFactory clients,
    IOptions<EuropeanValidationOptions> options,
    LogThrottle throttle,
    ILogger<RemoteEuropeanValidator> logger) : IEuropeanValidator
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "validation";

    /// <summary>
    /// The address of a validation.
    /// </summary>
    public const string ValidationsRoute = "/v1/validations";

    /// <summary>
    /// The address that tells whether the service has current trusted lists.
    /// </summary>
    public const string ReadyRoute = "/health/ready";

    /// <summary>
    /// The header with the length of the signed file; what follows it in the body is the original.
    /// </summary>
    public const string SignedLengthHeader = "ODC-Signed-Length";

    /// <summary>
    /// The largest answer: both reports as base64 with the conclusions.
    /// </summary>
    public const int MaxAnswer = 32 * 1024 * 1024;

    /// <summary>
    /// The largest report.
    /// </summary>
    public const int MaxReport = 10 * 1024 * 1024;

    /// <summary>
    /// The most signatures of an answer.
    /// </summary>
    private const int MaxSignatures = 1000;

    /// <summary>
    /// The length of a SHA-256 in hexadecimal digits.
    /// </summary>
    private const int DigestLength = 64;

    /// <summary>
    /// The most time-stamps of one signature an answer may tell of.
    /// </summary>
    private const int MaxTimeStamps = 64;

    /// <summary>
    /// How long the readiness waits for the service.
    /// </summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How the answer is read: what the protocol does not know is passed over, what it requires is required.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = false,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    /// <inheritdoc />
    public bool IsConfigured => options.Value.IsConfigured;

    /// <inheritdoc />
    public async Task<EuropeanValidationAnswer> ValidateAsync(ReadOnlyMemory<byte> signed, ReadOnlyMemory<byte> original, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return new EuropeanValidationAnswer(EuropeanValidationResult.Unavailable);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeLimit);
        using var request = CreateRequest(HttpMethod.Post, ValidationsRoute);
        request.Content = new ValidationUpload(signed, original);
        request.Headers.Add(SignedLengthHeader, signed.Length.ToString(CultureInfo.InvariantCulture));
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return new EuropeanValidationAnswer(EuropeanValidationResult.Done, await ReadAsync(response.Content, limit.Token));
            }

            var result = response.StatusCode switch
            {
                HttpStatusCode.UnprocessableEntity => EuropeanValidationResult.Refused,
                HttpStatusCode.ServiceUnavailable => EuropeanValidationResult.Busy,
                _ => EuropeanValidationResult.Unavailable,
            };
            if (result == EuropeanValidationResult.Unavailable && throttle.Count("validation:status") is { } count)
            {
                LogUnexpected((int)response.StatusCode, count);
            }

            return new EuropeanValidationAnswer(result);
        }
        catch (Exception exception) when (IsFailure(exception) || exception is JsonException or XmlException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (throttle.Count("validation:unavailable") is { } count)
            {
                LogUnavailable(count, exception);
            }

            return new EuropeanValidationAnswer(EuropeanValidationResult.Unavailable);
        }
    }

    /// <summary>
    /// Asks the service whether it has current trusted lists.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it answers so.</returns>
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        using var request = CreateRequest(HttpMethod.Get, ReadyRoute);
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
    /// Reads an answer whose length is declared and within the limit, and checks its form.
    /// </summary>
    /// <param name="content">The body of the answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The conclusions.</returns>
    /// <exception cref="JsonException">It is not one of the protocol.</exception>
    /// <exception cref="XmlException">The validation report is no XML.</exception>
    private static async Task<EuropeanValidation> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is not { } length || length is <= 0 or > MaxAnswer)
        {
            throw new JsonException("The answer declares no length, or one beyond the limit.");
        }

        var data = new byte[length];
        await using var body = await content.ReadAsStreamAsync(cancellationToken);
        await body.ReadExactlyAsync(data, cancellationToken);
        var answer = JsonSerializer.Deserialize<EuropeanValidation>(data, Json);
        if (answer is not { Signatures: { Count: > 0 and <= MaxSignatures } signatures, EtsiReport: { Length: > 0 and <= MaxReport } report, PdfReport: { Length: > 0 and <= MaxReport } pdf }
            || answer.ListsAt == default
            || !signatures.All(static s => s is not null && IsSound(s)))
        {
            throw new JsonException("The answer is not one of the protocol.");
        }

        if (!pdf.AsSpan().StartsWith("%PDF-"u8))
        {
            throw new JsonException("The report is no PDF.");
        }

        CheckXml(report);
        return answer;
    }

    /// <summary>
    /// Whether a conclusion has the form of one. Its texts are shown and kept, so nothing but short printable ASCII is taken.
    /// </summary>
    /// <param name="finding">The conclusion.</param>
    /// <returns>Whether it has.</returns>
    private static bool IsSound(EuropeanFinding finding)
        => IsDigest(finding.SignatureSha256)
            && (finding.CertificateSha256 is null || IsDigest(finding.CertificateSha256))
            && !string.IsNullOrEmpty(finding.Indication)
            && new[] { finding.Indication, finding.SubIndication, finding.Qualification, finding.Level }.All(static t => t is null || IsTerm(t))
            && (finding.Timestamps is null || (finding.Timestamps.Count <= MaxTimeStamps && finding.Timestamps.All(static t => t is not null && IsSound(t))));

    /// <summary>
    /// Whether a conclusion about a time-stamp has the form of one.
    /// </summary>
    /// <param name="stamp">The conclusion.</param>
    /// <returns>Whether it has.</returns>
    private static bool IsSound(EuropeanTimeStamp stamp)
        => !string.IsNullOrEmpty(stamp.Indication)
            && IsTerm(stamp.Indication)
            && (stamp.Qualification is null || IsTerm(stamp.Qualification))
            && (stamp.CertificateSha256 is null || IsDigest(stamp.CertificateSha256));

    /// <summary>
    /// Whether a text is a SHA-256 in lower-case hexadecimal digits.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsDigest(string? text) => text is { Length: DigestLength } && text.All(char.IsAsciiHexDigitLower);

    /// <summary>
    /// Whether a text may be a term of the tool.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it may.</returns>
    private static bool IsTerm(string text) => text.Length <= EuropeanFinding.TextMaxLength && text.All(static c => c is >= ' ' and <= '~');

    /// <summary>
    /// Reads the validation report through: well-formed, without a DTD, with the root of ETSI TS 119 102-2.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <exception cref="XmlException">It is not.</exception>
    private static void CheckXml(byte[] report)
    {
        using var stream = new MemoryStream(report, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxReport });
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "ValidationReport")
        {
            throw new XmlException("The report is not one of ETSI TS 119 102-2.");
        }

        while (reader.Read())
        {
            // Only whether it can be read to its end.
        }
    }

    /// <summary>
    /// Begins a request: HTTP/1.1, which is all the server of the JDK speaks, with the trace of the work it belongs to.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="route">The address.</param>
    /// <returns>The request.</returns>
    private HttpRequestMessage CreateRequest(HttpMethod method, string route)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.Url), route))
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        if (OdcTelemetry.CurrentTraceId() is { } trace)
        {
            request.Headers.Add(ProcessingHeaders.TraceId, trace);
        }

        return request;
    }

    /// <summary>
    /// Logs a service that cannot be reached or understood.
    /// </summary>
    /// <param name="count">How many such failures since the last line.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The European validation service (Validation:Url) did not answer as it should ({Count} since the last such line)")]
    private partial void LogUnavailable(int count, Exception exception);

    /// <summary>
    /// Logs an answer the protocol does not know.
    /// </summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="count">How many such answers since the last line.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The European validation service answered with the unexpected status {Status} ({Count} since the last such line)")]
    private partial void LogUnexpected(int status, int count);
}
