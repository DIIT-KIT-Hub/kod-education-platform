using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.RecordFilesSigned;

/// <summary>
/// <c>POST /api/v1/signing/journal</c>.
/// </summary>
internal sealed class RecordFilesSignedEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapPost("signing/journal", HandleAsync).WithTags("Signing");

    /// <summary>
    /// Records that the current user signed files with the file signing tool.
    /// </summary>
    /// <param name="record">The file names and signature parameters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        RecordFilesSignedCommand record,
        IRequestHandler<RecordFilesSignedCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(record, cancellationToken)).ToNoContent();
}
