using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;

/// <summary>
/// <c>POST</c> and <c>DELETE /api/v1/external-signing/document/signing-session</c>.
/// </summary>
internal sealed class ExternalSigningTurnEndpoint : IEndpoint
{
    /// <summary>
    /// The address of both.
    /// </summary>
    private const string Address = "signing-session";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPost(Address, BeginAsync);
        group.MapDelete(Address, EndAsync);
    }

    /// <summary>
    /// Takes or renews the turn.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to sign and how.</returns>
    private static async Task<Results<Ok<SigningSessionDto>, ProblemHttpResult>> BeginAsync(
        IRequestHandler<BeginExternalTurnCommand, Result<SigningSessionDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new BeginExternalTurnCommand(), cancellationToken)).ToOk();

    /// <summary>
    /// Gives the turn up.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> EndAsync(
        IRequestHandler<EndExternalTurnCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndExternalTurnCommand(), cancellationToken)).ToNoContent();
}
