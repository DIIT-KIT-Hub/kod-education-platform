using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;

/// <summary>
/// <c>GET /api/v1/counterparties/import/template</c>.
/// </summary>
internal sealed class GetCounterpartyImportTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("import/template", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage);

    /// <summary>
    /// Downloads the workbook to fill in for an import.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetCounterpartyImportTemplateQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetCounterpartyImportTemplateQuery(), cancellationToken)).ToFile();
}
