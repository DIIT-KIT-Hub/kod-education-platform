using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Platform.Infrastructure.Pdf;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Shared.Files;
using ODC.Processing.Core.Protocol;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Composition;

/// <summary>
/// PDFs made by the processing service: the cabinet reads each with its own strict reader before it becomes a document.
/// </summary>
public sealed class RemoteDocumentConverterTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_PDF_of_the_service_is_the_answer()
    {
        var pdf = TextDocumentPdf.Write(new TextDocument("Назва", "1", null, "Організація", "<p>Текст</p>"), PdfFonts.Embedded);

        Assert.Equal(pdf, (await ConvertAsync(HttpStatusCode.OK, pdf)).Ok());
    }

    [Fact]
    public async Task What_the_server_does_not_read_as_a_PDF_is_a_failure()
    {
        await AssertFailsAsync(LibreOfficeConverter.FailedCode, HttpStatusCode.OK, "<html></html>"u8.ToArray());
        await AssertFailsAsync(LibreOfficeConverter.FailedCode, HttpStatusCode.OK, "%PDF-1.7 broken"u8.ToArray());
    }

    [Fact]
    public async Task The_refusals_of_the_service_keep_the_codes_of_the_cabinet()
    {
        await AssertFailsAsync(LibreOfficeConverter.FailedCode, HttpStatusCode.UnprocessableEntity, [], ProcessingOutcomes.Failed);
        await AssertFailsAsync("conversion_busy", HttpStatusCode.ServiceUnavailable, [], ProcessingOutcomes.Busy);
        await AssertFailsAsync(ProcessingErrors.UnavailableCode, HttpStatusCode.InternalServerError, []);
        await AssertFailsAsync(ProcessingErrors.UnavailableCode, HttpStatusCode.OK, new byte[ProcessingLimits.MaxPdfBytes + 1]);
    }

    /// <summary>
    /// Asserts how a conversion fails.
    /// </summary>
    /// <param name="code">The error code.</param>
    /// <param name="status">The status of the service's answer.</param>
    /// <param name="content">Its content.</param>
    /// <param name="outcome">The reason it names.</param>
    /// <returns>A task.</returns>
    private static async Task AssertFailsAsync(string code, HttpStatusCode status, byte[] content, string? outcome = null)
    {
        var result = await ConvertAsync(status, content, outcome);
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error?.Code);
    }

    /// <summary>
    /// Converts a document with a service that gives one answer.
    /// </summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="content">Its content.</param>
    /// <param name="outcome">The reason it names.</param>
    /// <returns>The result.</returns>
    private static async Task<Result<byte[]>> ConvertAsync(HttpStatusCode status, byte[] content, string? outcome = null)
    {
        using var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(content) };
        if (outcome is not null)
        {
            response.Headers.Add(ProcessingHeaders.Outcome, outcome);
        }

        using var service = new Service(response);
        var client = new ProcessingClient(service, Options.Create(new ProcessingOptions { Url = "https://processing.test:8443" }), NullLogger<ProcessingClient>.Instance);
        return await new RemoteDocumentConverter(client, NullLogger<RemoteDocumentConverter>.Instance).ToPdfAsync([1, 2, 3], Token);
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
            Assert.Equal(new Uri("https://processing.test:8443/v1/conversions/docx-to-pdf"), request.RequestUri);
            Assert.Equal([1, 2, 3], await request.Content!.ReadAsByteArrayAsync(cancellationToken));
            return response;
        }
    }
}
