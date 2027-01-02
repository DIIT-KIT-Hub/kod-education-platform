using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Search.Options;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Platform.Infrastructure.Processing;
using ODC.Processing.Core.Protocol;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The words the processing service reads of a scan: only an answer exactly in the format is taken, and nothing in it but
/// text. And the setting that turns it on.
/// </summary>
public sealed class RemoteTextRecognizerTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_words_are_taken_without_what_is_no_text()
    {
        var answer = await RecognizeAsync(HttpStatusCode.OK, RecognitionFrame.Write(new RecognizedText("Наказ\0 \uE000про\uE001\fвідпустку\u0007", 2, true)));

        Assert.Equal((RecognitionVerdict.Recognized, true), (answer.Verdict, answer.IsTruncated));
        Assert.DoesNotContain(answer.Text, static c => c is '\0' or '\uE000' or '\uE001' or '\f' or '\u0007');
        Assert.Equal(["Наказ", "про", "відпустку"], answer.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(new RecognitionAnswer(RecognitionVerdict.Recognized), await RecognizeAsync(HttpStatusCode.OK, RecognitionFrame.Write(new RecognizedText(string.Empty, 1, false))));
    }

    [Fact]
    public async Task An_answer_says_where_a_long_scan_goes_on()
    {
        var part = await RecognizeAsync(HttpStatusCode.OK, RecognitionFrame.Write(new RecognizedText("перша\fдруга", 2, false, 3)));
        var blank = await RecognizeAsync(HttpStatusCode.OK, RecognitionFrame.Write(new RecognizedText(string.Empty, 0, true, 51)));

        Assert.Equal(new RecognitionAnswer(RecognitionVerdict.Recognized, "перша друга", false, 3), part);
        Assert.Equal(new RecognitionAnswer(RecognitionVerdict.Recognized, string.Empty, true, 51), blank);
    }

    [Fact]
    public async Task An_answer_in_another_form_is_no_answer()
    {
        var frame = RecognitionFrame.Write(new RecognizedText("text", 1, false));
        byte[] otherVersion = [.. frame];
        otherVersion[7] = 1;
        byte[] noPages = [.. frame];
        noPages[11] = 0;
        byte[][] wrong = ["Just a text of some length"u8.ToArray(), otherVersion, noPages, [.. frame, 0xC3], frame[..10], new byte[RecognitionFrame.MaxLength + 1]];

        foreach (var content in wrong)
        {
            Assert.Equal(RecognitionVerdict.Unavailable, (await RecognizeAsync(HttpStatusCode.OK, content)).Verdict);
        }
    }

    [Fact]
    public async Task The_refusals_of_the_service_tell_a_scan_from_a_service_that_cannot()
    {
        foreach (var outcome in (string[])[ProcessingOutcomes.NotAnImage, ProcessingOutcomes.TooComplex, ProcessingOutcomes.Failed])
        {
            Assert.Equal(RecognitionVerdict.Refused, (await RecognizeAsync(HttpStatusCode.UnprocessableEntity, [], outcome)).Verdict);
        }

        Assert.Equal(RecognitionVerdict.Busy, (await RecognizeAsync(HttpStatusCode.ServiceUnavailable, [], ProcessingOutcomes.Busy)).Verdict);
        Assert.Equal(RecognitionVerdict.Unavailable, (await RecognizeAsync(HttpStatusCode.InternalServerError, [])).Verdict);

        // Larger than the service takes: it is not even asked.
        Assert.Equal(RecognitionVerdict.Refused, (await RecognizeAsync(HttpStatusCode.InternalServerError, [], length: ProcessingLimits.MaxScanBytes + 1)).Verdict);
    }

    [Theory]
    [InlineData(false, "", true)]
    [InlineData(true, "", false)]
    [InlineData(true, "https://processing.test:8443", true)]
    public void Turned_on_it_needs_the_processing_service(bool enabled, string url, bool accepted)
    {
        var result = new RecognitionSettings(Options.Create(new ProcessingOptions { Url = url })).Validate(null, new RecognitionOptions { Enabled = enabled });

        Assert.Equal(accepted, result.Succeeded);
        Assert.Equal(!accepted, result.FailureMessage?.Contains("Processing:Url", StringComparison.Ordinal) ?? false);
    }

    /// <summary>
    /// Sends a scan to a service that gives one answer.
    /// </summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="content">Its content.</param>
    /// <param name="outcome">The reason it names.</param>
    /// <param name="length">The length the scan is said to have.</param>
    /// <returns>What the cabinet makes of it.</returns>
    private static async Task<RecognitionAnswer> RecognizeAsync(HttpStatusCode status, byte[] content, string? outcome = null, long length = 3)
    {
        using var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(content) };
        if (outcome is not null)
        {
            response.Headers.Add(ProcessingHeaders.Outcome, outcome);
        }

        using var service = new Service(response);
        using var scan = new MemoryStream([1, 2, 3]);
        var client = new ProcessingClient(service, Options.Create(new ProcessingOptions { Url = "https://processing.test:8443" }), NullLogger<ProcessingClient>.Instance);
        return await new RemoteTextRecognizer(client, Options.Create(new RecognitionOptions()), NullLogger<RemoteTextRecognizer>.Instance).RecognizeAsync(scan, length, 1, 300, Token);
    }

    /// <summary>
    /// A service with one answer.
    /// </summary>
    /// <param name="response">The answer.</param>
    private sealed class Service(HttpResponseMessage response) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(new Uri("https://processing.test:8443/v1/recognitions"), request.RequestUri);
            Assert.Equal([1, 2, 3], await request.Content!.ReadAsByteArrayAsync(cancellationToken));
            return response;
        }
    }
}
