using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;

/// <summary>
/// <c>DELETE /api/v1/documents/{id}/external-invitations/{invitationId}</c>.
/// </summary>
internal sealed class RevokeInvitationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/external-invitations/{invitationId:guid}", HandleAsync).RequirePermission(Permissions.Documents.Create);

    /// <summary>
    /// Ends an invitation.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="invitationId">The invitation.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid invitationId,
        IRequestHandler<RevokeInvitationCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RevokeInvitationCommand(id, invitationId), cancellationToken)).ToNoContent();
}
