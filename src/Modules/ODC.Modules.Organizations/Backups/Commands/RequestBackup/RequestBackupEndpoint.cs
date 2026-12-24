using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Organizations.Backups.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Backups.Commands.RequestBackup;

/// <summary>
/// <c>POST /api/v1/backups</c>.
/// </summary>
internal sealed class RequestBackupEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(BackupRateLimitPolicies.BackupRequests);

    /// <summary>
    /// Asks for a backup of the platform or of one organization. A server makes it in the background: the list shows it.
    /// </summary>
    /// <param name="backup">What to back up.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the identifier of its record.</returns>
    private static async Task<Results<Accepted<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        RequestBackupDto backup,
        IRequestHandler<RequestBackupCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RequestBackupCommand(backup.OrganizationId), cancellationToken);
        return result.IsSuccess ? TypedResults.Accepted($"{ApiRoutes.Root}/backups", new CreatedIdDto(result.Value)) : result.Error.ToProblem();
    }
}
