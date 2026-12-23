using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;

/// <summary>
/// <c>GET /api/v1/signing/files/limits</c>.
/// </summary>
internal sealed class GetSignedFileLimitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("files/limits", HandleAsync)
            .RequirePermission(Permissions.Signing.Use);

    /// <summary>
    /// Answers the current user's space and the limits of keeping a signed file.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The limits.</returns>
    private static async Task<Results<Ok<SignedFileLimitsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetSignedFileLimitsQuery, Result<SignedFileLimitsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSignedFileLimitsQuery(), cancellationToken)).ToOk();
}
