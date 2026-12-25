using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.PatchScimUser;

/// <summary>
/// <c>PATCH /api/v1/scim/v2/Users/{id}</c>.
/// </summary>
internal sealed class PatchScimUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPatch("Users/{id}", HandleAsync).LimitRequestSize(ScimBodies.MaxBody);

    /// <summary>
    /// Changes some attributes of a person the connection keeps.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person.</returns>
    private static async Task<IResult> HandleAsync(
        string id,
        HttpContext context,
        ScimAddress address,
        IRequestHandler<PatchScimUserCommand, Result<ProvisionedAccountDto>> handler,
        CancellationToken cancellationToken)
    {
        var (body, refusal) = await ScimBodies.ReadAsync(context, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var command = new PatchScimUserCommand(context.User.ScimConnectionId ?? Guid.Empty, ScimPeople.IdOf(id), ScimPeople.IfMatchOf(context.Request), body);
        return ScimPeople.Answer(context, await handler.HandleAsync(command, cancellationToken), address);
    }
}
