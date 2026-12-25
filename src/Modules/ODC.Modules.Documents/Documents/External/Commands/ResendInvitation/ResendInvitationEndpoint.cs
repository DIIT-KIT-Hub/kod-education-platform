using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;

/// <summary>
/// <c>POST /api/v1/documents/{id}/external-invitations/{invitationId}/letters</c>.
/// </summary>
internal sealed class ResendInvitationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/external-invitations/{invitationId:guid}/letters", HandleAsync).RequirePermission(Permissions.Documents.Create);

    /// <summary>
    /// Sends a new code.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid invitationId,
        IRequestHandler<ResendInvitationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ResendInvitationCommand(id, invitationId), cancellationToken)).ToNoContent();
}
