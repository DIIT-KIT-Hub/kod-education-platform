using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimUser;

/// <summary>
/// <c>GET /api/v1/scim/v2/Users/{id}</c>.
/// </summary>
internal sealed class GetScimUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("Users/{id}", HandleAsync);

    /// <summary>
    /// Reads a person the connection keeps.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person, or 304 when the caller has this version.</returns>
    private static async Task<IResult> HandleAsync(
        string id,
        HttpContext context,
        ScimAddress address,
        IRequestHandler<GetScimUserQuery, Result<ProvisionedAccountDto>> handler,
        CancellationToken cancellationToken)
    {
        var account = await handler.HandleAsync(new GetScimUserQuery(context.User.ScimConnectionId ?? Guid.Empty, ScimPeople.IdOf(id)), cancellationToken);
        if (account.IsSuccess && context.Request.Headers.IfNoneMatch is { Count: > 0 } known && ScimVersions.Match(known.ToString(), account.Value.Version))
        {
            context.Response.Headers.ETag = ScimVersions.Tag(account.Value.Version);
            return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        }

        return ScimPeople.Answer(context, account, address);
    }
}
