using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// <c>POST /api/v1/documents/{id}/signing-session</c>.
/// </summary>
internal sealed class BeginSigningTurnEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/signing-session", HandleAsync)
            .RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal);

    /// <summary>
    /// Takes the turn to sign the document and returns the version to add the signature to (409 while another signer
    /// holds the turn).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signing session.</returns>
    private static async Task<Results<Ok<SigningSessionDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new BeginSigningTurnCommand(id), cancellationToken)).ToOk();
}
