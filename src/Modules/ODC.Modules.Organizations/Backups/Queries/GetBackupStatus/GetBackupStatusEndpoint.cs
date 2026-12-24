using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Queries.GetBackupStatus;

/// <summary>
/// <c>GET /api/v1/backups/status</c>.
/// </summary>
internal sealed class GetBackupStatusEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("status", HandleAsync);

    /// <summary>
    /// Tells the newest backup of the platform and of every organization, and which of them need attention.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status.</returns>
    private static async Task<Results<Ok<BackupStatusDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetBackupStatusQuery, Result<BackupStatusDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetBackupStatusQuery(), cancellationToken)).ToOk();
}
