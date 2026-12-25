using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Templates.Queries.DownloadDocumentTemplate;

/// <summary>
/// <c>GET /api/v1/document-templates/{id}/file</c>.
/// </summary>
internal sealed class DownloadDocumentTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/file", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the file of a template as it was uploaded.
    /// </summary>
    /// <param name="id">The template.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DownloadDocumentTemplateQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadDocumentTemplateQuery(id), cancellationToken)).ToFile();
}
