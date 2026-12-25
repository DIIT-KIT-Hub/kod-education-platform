using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Shared.Files;
using ODC.Processing.Core.Protocol;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Has the processing service make the PDFs (<c>Processing:Url</c>). What comes back is a PDF only when the server's own
/// strict reader reads it (<see cref="ConvertedPdf"/>), as with a program on this very server.
/// </summary>
/// <param name="client">The client of the service.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RemoteDocumentConverter(ProcessingClient client, ILogger<RemoteDocumentConverter> logger) : IDocumentConverter
{
    /// <inheritdoc />
    public bool IsConfigured => true;

    /// <inheritdoc />
    public async Task<Result<byte[]>> ToPdfAsync(byte[] docx, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(docx);
        if (docx.Length is 0 or > (int)ProcessingLimits.MaxDocumentBytes)
        {
            return LibreOfficeConverter.Failed();
        }

        using var input = new MemoryStream(docx, writable: false);
        var answer = await client.SendAsync(ProcessingRoutes.DocxToPdf, input, docx.Length, ProcessingLimits.MaxPdfBytes, [], cancellationToken);
        switch (answer.Result)
        {
            case ProcessingResult.Done when answer.Content is { } pdf && ConvertedPdf.IsReadable(pdf):
                return pdf;
            case ProcessingResult.Done:
                LogUnreadable();
                return LibreOfficeConverter.Failed();
            case ProcessingResult.Failed:
                // The service's own log tells how the program failed; the trace of the request is in both.
                LogFailed();
                return LibreOfficeConverter.Failed();
            case ProcessingResult.Busy:
                return ConversionLane.Busy();
            default:
                return ProcessingErrors.Unavailable();
        }
    }

    /// <summary>
    /// Logs an answer the strict reader refuses.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service answered with a file the server does not read as a PDF")]
    private partial void LogUnreadable();

    /// <summary>
    /// Logs a conversion the service could not do.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "The processing service could not make a PDF of a document; its log tells why")]
    private partial void LogFailed();
}
