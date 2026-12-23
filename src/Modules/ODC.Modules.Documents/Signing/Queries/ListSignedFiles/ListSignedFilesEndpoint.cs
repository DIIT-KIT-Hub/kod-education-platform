using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// <c>GET /api/v1/signing/files</c>.
/// </summary>
internal sealed class ListSignedFilesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("files", HandleAsync)
            .RequirePermission(Permissions.Signing.Use);

    /// <summary>
    /// Lists the current user's signed files.
    /// </summary>
    /// <param name="query">The page and the search.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page with the space used.</returns>
    private static async Task<Results<Ok<SignedFilesDto>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListSignedFilesQuery query,
        IRequestHandler<ListSignedFilesQuery, Result<SignedFilesDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
