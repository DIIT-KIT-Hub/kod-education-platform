using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.SigningTurn;

/// <summary>
/// <c>POST</c> and <c>DELETE /api/v1/documents/{id}/signing-session</c>.
/// </summary>
internal sealed class SigningTurnEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var documents = DocumentService.MapDocuments(api);
        documents.MapPost("{id:guid}/signing-session", BeginTurnAsync).RequirePermission(Permissions.Documents.Sign);
        documents.MapDelete("{id:guid}/signing-session", EndAsync).RequirePermission(Permissions.Documents.Sign);
    }

    /// <summary>
    /// Takes the turn to sign the document and returns the version to add the signature to (409 while another signer
    /// holds the turn).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signing session.</returns>
    private static async Task<Results<Ok<SigningSessionDto>, ProblemHttpResult>> BeginTurnAsync(Guid id, IRequestHandler<BeginSigningTurnCommand, Result<SigningSessionDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new BeginSigningTurnCommand(id), cancellationToken)).ToOk();

    /// <summary>
    /// Gives up the turn to sign the document (the signing window was closed).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> EndAsync(Guid id, IRequestHandler<EndSigningTurnCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndSigningTurnCommand(id), cancellationToken)).ToNoContent();
}
