using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/signing-session</c>.
/// </summary>
internal sealed class EndSigningTurnEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/signing-session", HandleAsync)
            .RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal);

    /// <summary>
    /// Gives up the turn to sign the document (the signing window was closed).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<EndSigningTurnCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndSigningTurnCommand(id), cancellationToken)).ToNoContent();
}
