using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.CreateResolution;

/// <summary>
/// <c>POST /api/v1/documents/{id}/resolutions</c>.
/// </summary>
internal sealed class CreateResolutionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Writes a resolution on a document that is with its participants, signed or approved.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">What is asked, by when and of whom.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the new resolution.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionRequestDto body,
        IRequestHandler<CreateResolutionCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateResolutionCommand(id, body.ToDraft()), cancellationToken)).ToCreated(created => $"{ApiRoutes.Root}/resolutions/{created}");
}
