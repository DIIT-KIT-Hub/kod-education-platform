using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.CreateUser;

/// <summary>
/// <c>POST /api/v1/users</c>.
/// </summary>
internal sealed class CreateUserEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => UserDirectory.MapUsers(api).MapPost(string.Empty, HandleAsync).RequirePermission(Permissions.Users.Manage);

    /// <summary>
    /// Creates an account without a password; the owner gets the invitation to activate it.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<UserIdResponseDto>, ProblemHttpResult>> HandleAsync(
        UserFormDto user,
        IRequestHandler<CreateUserCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateUserCommand(user), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"{ApiEndpoints.Base}/users/{result.Value}", new UserIdResponseDto(result.Value))
            : result.Error.ToProblem();
    }
}
