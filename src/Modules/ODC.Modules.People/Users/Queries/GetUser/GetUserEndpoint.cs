using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// <c>GET /api/v1/users/{id}</c>.
/// </summary>
internal sealed class GetUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUsers(api).MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a user account.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account.</returns>
    private static async Task<Results<Ok<UserDetailsDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetUserQuery, Result<UserDetailsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUserQuery(id), cancellationToken)).ToOk();
}
