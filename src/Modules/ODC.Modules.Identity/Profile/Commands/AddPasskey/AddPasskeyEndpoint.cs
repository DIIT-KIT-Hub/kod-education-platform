using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.AddPasskey;

/// <summary>
/// <c>POST /api/v1/profile/passkeys</c>.
/// </summary>
internal sealed class AddPasskeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Adds the passkey the browser made.
    /// </summary>
    /// <param name="passkey">The browser's answer and the passkey's name.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>passkey_not_added</c> when the answer is refused or too late.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        NewPasskeyRequestDto passkey,
        IRequestHandler<AddPasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddPasskeyCommand(passkey.Credential, passkey.Name), cancellationToken)).ToNoContent();
}
