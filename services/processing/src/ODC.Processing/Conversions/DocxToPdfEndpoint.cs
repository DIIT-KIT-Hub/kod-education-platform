using ODC.Processing.Core.Protocol;
using ODC.Processing.Hosting;

namespace ODC.Processing.Conversions;

/// <summary>
/// <c>POST /v1/conversions/docx-to-pdf</c>: makes a PDF of a .docx file. The cabinet checks the result; nobody does here.
/// </summary>
internal static class DocxToPdfEndpoint
{
    /// <summary>
    /// Handles a request. The body is read only once the document has its turn.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="converter">The converter.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, DocumentConverter converter)
    {
        if (!Refusals.HasLength(context, ProcessingLimits.MaxDocumentBytes, out _))
        {
            return;
        }

        if (await converter.ConvertAsync(context.Request.Body, context.RequestAborted) is not { } outcome)
        {
            Refusals.Busy(context.Response);
            return;
        }

        // A client that went away in the middle of its upload looks like a failed run.
        context.RequestAborted.ThrowIfCancellationRequested();
        if (outcome.Result is not { } pdf)
        {
            Refusals.NoResult(context.Response, ProcessingOutcomes.Failed);
            return;
        }

        context.Response.ContentType = "application/pdf";
        context.Response.ContentLength = pdf.Length;
        await context.Response.Body.WriteAsync(pdf, context.RequestAborted);
    }
}
