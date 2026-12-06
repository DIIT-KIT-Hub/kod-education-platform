using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUserImportTemplate;

/// <summary>
/// <c>GET /api/v1/user-imports/template</c>.
/// </summary>
internal sealed class GetUserImportTemplateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUserImports(api).MapGet("template", HandleAsync);

    /// <summary>
    /// Downloads the import template with sample rows.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetUserImportTemplateQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken,
        SpreadsheetFormat format = SpreadsheetFormat.Xlsx)
        => (await handler.HandleAsync(new GetUserImportTemplateQuery(format), cancellationToken)).ToFile();
}
