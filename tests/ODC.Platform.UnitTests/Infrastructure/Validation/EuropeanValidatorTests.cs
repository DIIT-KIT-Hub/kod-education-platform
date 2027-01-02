using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Platform.UnitTests.Infrastructure.Validation;

/// <summary>
/// The client of the European validation service: what it sends, that only an answer exactly in the form of the protocol is taken, and
/// that every failure is an answer, never an exception.
/// </summary>
public sealed class EuropeanValidatorTests
{
    /// <summary>
    /// The digest of the signature the answers speak of.
    /// </summary>
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>
    /// The digest of the signer's certificate.
    /// </summary>
    private const string Certificate = "1123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>
    /// The digest of the certificate of the time-stamping service.
    /// </summary>
    private const string StampService = "2123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>
    /// A report in the form of ETSI TS 119 102-2.
    /// </summary>
    private const string Report = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><ValidationReport xmlns=\"http://uri.etsi.org/19102/v1.4.1#\"><a/></ValidationReport>";

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_conclusion_is_taken_in_the_words_of_the_tool()
    {
        var (answer, request) = await AskAsync(HttpStatusCode.OK, Answer());

        Assert.Equal(EuropeanValidationResult.Done, answer.Result);
        var finding = Assert.Single(answer.Validation!.Signatures);
        var at = new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(new EuropeanFinding(Digest, "INDETERMINATE", "TRY_LATER", "QESig", at, EuropeanTimeSource.TimeStamp, "PAdES-BASELINE-T", Certificate), finding with { Timestamps = null });

        // Whose certificate the tool judged, and what it made of every time-stamp: a signature of a route rests on both.
        Assert.Equal([new EuropeanTimeStamp("PASSED", StampService, "QTSA", at), new EuropeanTimeStamp("INDETERMINATE")], finding.Timestamps);
        Assert.Equal(Report, Encoding.UTF8.GetString(answer.Validation.EtsiReport));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(answer.Validation.PdfReport), StringComparison.Ordinal);
        Assert.Equal(("https://validation.test:8443/v1/validations", "3", HttpVersion.Version11), (request.Address, request.SignedLength, request.Version));
        Assert.Equal([1, 2, 3, 4, 5], request.Body);
    }

    [Theory]
    [InlineData("\"signatureSha256\":\"" + Digest + "\"", "\"signatureSha256\":\"ABC\"")]
    [InlineData("\"certificateSha256\":\"" + Certificate + "\"", "\"certificateSha256\":\"abc\"")]
    [InlineData("\"certificateSha256\":\"" + StampService + "\"", "\"certificateSha256\":\"" + Digest + "0\"")]
    [InlineData("{\"indication\":\"INDETERMINATE\"}", "{\"indication\":\"\"}")]
    [InlineData("{\"indication\":\"INDETERMINATE\"}", "null")]
    [InlineData("\"qualification\":\"QTSA\"", "\"qualification\":\"кваліфікована\"")]
    [InlineData("\"indication\":\"INDETERMINATE\",\"subIndication\"", "\"indication\":\"\",\"subIndication\"")]
    [InlineData("\"indication\":\"INDETERMINATE\",\"subIndication\"", "\"indication\":\"дійсний\",\"subIndication\"")]
    [InlineData("\"timeSource\":\"TimeStamp\"", "\"timeSource\":\"Guess\"")]
    [InlineData("\"timeSource\":\"TimeStamp\"", "\"timeSource\":1")]
    [InlineData("\"listsAt\":\"2026-11-02T06:00:00Z\",", "")]
    public async Task An_answer_in_another_form_is_no_answer(string part, string other)
    {
        var whole = Answer();
        Assert.Contains(part, whole, StringComparison.Ordinal);

        Assert.Equal(EuropeanValidationResult.Unavailable, (await AskAsync(HttpStatusCode.OK, whole.Replace(part, other, StringComparison.Ordinal))).Answer.Result);
    }

    [Theory]
    [InlineData("<html/>", "%PDF-1.4")]
    [InlineData("<ValidationReport>", "%PDF-1.4")]
    [InlineData("<!DOCTYPE ValidationReport [<!ENTITY a \"b\">]><ValidationReport>&a;</ValidationReport>", "%PDF-1.4")]
    [InlineData(Report, "no PDF")]
    public async Task A_report_of_another_kind_is_not_kept(string etsi, string pdf)
        => Assert.Equal(EuropeanValidationResult.Unavailable, (await AskAsync(HttpStatusCode.OK, Answer(etsi, pdf))).Answer.Result);

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, EuropeanValidationResult.Refused)]
    [InlineData(HttpStatusCode.ServiceUnavailable, EuropeanValidationResult.Busy)]
    [InlineData(HttpStatusCode.InternalServerError, EuropeanValidationResult.Unavailable)]
    [InlineData(HttpStatusCode.Forbidden, EuropeanValidationResult.Unavailable)]
    public async Task A_refusal_of_the_file_differs_from_a_service_that_cannot(HttpStatusCode status, EuropeanValidationResult expected)
        => Assert.Equal(new EuropeanValidationAnswer(expected), (await AskAsync(status, string.Empty)).Answer);

    [Fact]
    public async Task A_service_that_is_down_is_an_answer_and_one_not_configured_is_not_asked()
    {
        using var down = new Service(null);
        Assert.Equal(EuropeanValidationResult.Unavailable, (await Validator(down).ValidateAsync(new byte[] { 1 }, default, TimeSpan.FromSeconds(5), Token)).Result);
        Assert.Equal(1, down.Requests);

        var without = Validator(down, string.Empty);
        Assert.False(without.IsConfigured);
        Assert.Equal(EuropeanValidationResult.Unavailable, (await without.ValidateAsync(new byte[] { 1 }, default, TimeSpan.FromSeconds(5), Token)).Result);
        Assert.Equal(1, down.Requests);
    }

    /// <summary>
    /// An answer of the service.
    /// </summary>
    /// <param name="etsi">The validation report.</param>
    /// <param name="pdf">The PDF report.</param>
    /// <returns>The JSON as the service writes it (<c>JsonTest</c> of the service).</returns>
    private static string Answer(string etsi = Report, string pdf = "%PDF-1.4 report")
        => "{\"signatures\":[{\"signatureSha256\":\"" + Digest + "\",\"certificateSha256\":\"" + Certificate + "\",\"indication\":\"INDETERMINATE\",\"subIndication\":\"TRY_LATER\",\"qualification\":\"QESig\","
            + "\"signer\":\"Maria Example\",\"issuer\":\"QTSP CA\",\"serialNumber\":\"1a\",\"signingTime\":\"2026-11-01T08:00:00Z\",\"timeSource\":\"TimeStamp\",\"level\":\"PAdES-BASELINE-T\","
            + "\"timestamps\":[{\"certificateSha256\":\"" + StampService + "\",\"indication\":\"PASSED\",\"qualification\":\"QTSA\",\"time\":\"2026-11-01T08:00:00Z\"},{\"indication\":\"INDETERMINATE\"}]}],"
            + "\"listsAt\":\"2026-11-02T06:00:00Z\",\"etsiReport\":\"" + Base64(etsi) + "\",\"pdfReport\":\"" + Base64(pdf) + "\"}";

    /// <summary>
    /// Writes a text as base64.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The base64 of its UTF-8.</returns>
    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    /// <summary>
    /// Makes the client.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <param name="url">Its address.</param>
    /// <returns>The client.</returns>
    private static RemoteEuropeanValidator Validator(Service service, string url = "https://validation.test:8443")
        => new(service, Options.Create(new EuropeanValidationOptions { Url = url }), new LogThrottle(TimeProvider.System), NullLogger<RemoteEuropeanValidator>.Instance);

    /// <summary>
    /// Sends three bytes with an original of two to a service that gives one answer.
    /// </summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="content">Its content.</param>
    /// <returns>What the cabinet makes of it and what it sent.</returns>
    private static async Task<(EuropeanValidationAnswer Answer, Service Request)> AskAsync(HttpStatusCode status, string content)
    {
        using var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(content)) };
        using var service = new Service(response);
        return (await Validator(service).ValidateAsync(new byte[] { 1, 2, 3 }, new byte[] { 4, 5 }, TimeSpan.FromSeconds(5), Token), service);
    }

    /// <summary>
    /// A service with one answer, or none.
    /// </summary>
    /// <param name="response">The answer; <see langword="null"/>: it cannot be reached.</param>
    private sealed class Service(HttpResponseMessage? response) : HttpMessageHandler, IHttpClientFactory
    {
        public string Address { get; private set; } = string.Empty;

        public string SignedLength { get; private set; } = string.Empty;

        public Version? Version { get; private set; }

        public byte[] Body { get; private set; } = [];

        public int Requests { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Address = request.RequestUri!.AbsoluteUri;
            SignedLength = request.Headers.GetValues(RemoteEuropeanValidator.SignedLengthHeader).Single();
            Version = request.Version;
            Body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return response ?? throw new HttpRequestException("No route to the service.");
        }
    }
}
