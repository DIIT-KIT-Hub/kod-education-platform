using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.RemoveScimUser;

/// <summary>
/// <c>DELETE /api/v1/scim/v2/Users/{id}</c>.
/// </summary>
internal sealed class RemoveScimUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("Users/{id}", HandleAsync);

    /// <summary>
    /// Blocks a person the connection keeps and takes away the position it gave; the account is never deleted.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="context">The request.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>No content.</returns>
    private static async Task<IResult> HandleAsync(string id, HttpContext context, IRequestHandler<RemoveScimUserCommand, Result> handler, CancellationToken cancellationToken)
    {
        var command = new RemoveScimUserCommand(context.User.ScimConnectionId ?? Guid.Empty, ScimPeople.IdOf(id), ScimPeople.IfMatchOf(context.Request));
        var removed = await handler.HandleAsync(command, cancellationToken);
        return removed.IsSuccess ? TypedResults.NoContent() : ScimAnswers.Refuse(context, removed.Error);
    }
}
