using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// <c>POST /api/v1/user-exports</c>.
/// </summary>
internal sealed class ExportUserSearchEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Exports the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="export">The number with the filters and the format.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        UserExportRequestDto export,
        IRequestHandler<ExportUsersQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportUsersQuery(export.ToFilter(), export.Format!.Value, export.TaxNumber ?? string.Empty), cancellationToken)).ToFile();
}
