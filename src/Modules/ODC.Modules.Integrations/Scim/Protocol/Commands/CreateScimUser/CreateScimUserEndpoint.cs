using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Commands.CreateScimUser;

/// <summary>
/// <c>POST /api/v1/scim/v2/Users</c>.
/// </summary>
internal sealed class CreateScimUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("Users", HandleAsync).LimitRequestSize(ScimBodies.MaxBody);

    /// <summary>
    /// Creates an account with the position the connection gives and invites the person.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person.</returns>
    private static async Task<IResult> HandleAsync(
        HttpContext context,
        ScimAddress address,
        IRequestHandler<CreateScimUserCommand, Result<ProvisionedAccountDto>> handler,
        CancellationToken cancellationToken)
    {
        var (body, refusal) = await ScimBodies.ReadAsync(context, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        var created = await handler.HandleAsync(new CreateScimUserCommand(context.User.ScimConnectionId ?? Guid.Empty, body), cancellationToken);
        if (!created.IsSuccess)
        {
            return ScimAnswers.Refuse(context, created.Error);
        }

        var baseUrl = address.Build();
        context.Response.Headers.Location = ScimResources.LocationOf(created.Value.Id, baseUrl);
        context.Response.Headers.ETag = ScimVersions.Tag(created.Value.Version);
        return ScimAnswers.Json(ScimResources.User(created.Value, baseUrl), StatusCodes.Status201Created);
    }
}
