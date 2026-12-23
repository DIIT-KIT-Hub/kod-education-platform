using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.RemovePasskey;

/// <summary>
/// <c>DELETE /api/v1/profile/passkeys/{id}</c>.
/// </summary>
internal sealed class RemovePasskeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Removes a passkey: it signs in no more. Needs a fresh confirmation with a second factor (403
    /// <c>step_up_required</c>, audit AUTH-04).
    /// </summary>
    /// <param name="id">The passkey.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RemovePasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemovePasskeyCommand(id), cancellationToken)).ToNoContent();
}
