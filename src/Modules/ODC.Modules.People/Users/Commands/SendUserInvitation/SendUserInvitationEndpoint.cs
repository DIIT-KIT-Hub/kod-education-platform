using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.SendUserInvitation;

/// <summary>
/// <c>POST /api/v1/users/{id}/invitations</c>.
/// </summary>
internal sealed class SendUserInvitationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => UserDirectory.MapUsers(api).MapPost("{id:guid}/invitations", HandleAsync).RequirePermission(Permissions.Users.Security);

    /// <summary>
    /// Sends the invitation to activate the account again.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<SendUserInvitationCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SendUserInvitationCommand(id), cancellationToken)).ToNoContent();
}
