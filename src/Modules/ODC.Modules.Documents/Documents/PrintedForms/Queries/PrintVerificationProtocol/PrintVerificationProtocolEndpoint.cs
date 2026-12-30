using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;

/// <summary>
/// <c>GET /api/v1/documents/{id}/protocol.pdf</c>.
/// </summary>
internal sealed class PrintVerificationProtocolEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/protocol.pdf", HandleAsync);

    /// <summary>
    /// Returns the verification protocol as a PDF, from what the cabinet stored when it received the signatures: nothing is
    /// verified again.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="inline">Whether the browser shows the PDF instead of saving it.</param>
    /// <returns>The PDF.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<PrintVerificationProtocolQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken,
        bool inline = false)
        => (await handler.HandleAsync(new PrintVerificationProtocolQuery(id), cancellationToken)).ToPrintedFile(response, inline);
}
