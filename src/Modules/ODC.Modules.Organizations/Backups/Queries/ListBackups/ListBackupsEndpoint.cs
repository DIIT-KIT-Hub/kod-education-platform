using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Backups.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Queries.ListBackups;

/// <summary>
/// <c>GET /api/v1/backups</c>.
/// </summary>
internal sealed class ListBackupsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the backups of the platform and of the organizations, newest first unless another order is asked for.
    /// </summary>
    /// <param name="query">The filter and the paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    private static async Task<Results<Ok<PagedResult<BackupRunDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListBackupsQuery query,
        IRequestHandler<ListBackupsQuery, Result<PagedResult<BackupRunDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
