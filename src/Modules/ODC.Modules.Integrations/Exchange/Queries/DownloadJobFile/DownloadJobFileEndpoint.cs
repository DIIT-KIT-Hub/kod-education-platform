using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.DownloadJobFile;

/// <summary>
/// <c>GET /api/v1/jobs/{id}/file</c>.
/// </summary>
internal sealed class DownloadJobFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/file", HandleAsync)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Exchange)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the file of one of one's own exports (409 <c>job_rights_changed</c> when one's rights are no longer those
    /// it was made with, <c>job_file_unavailable</c> when it is not ready or was deleted).
    /// </summary>
    /// <param name="id">The job.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file as an attachment.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DownloadJobFileQuery, Result<DownloadableFile>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadJobFileQuery(id), cancellationToken)).ToFile();
}
