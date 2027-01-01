using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;

/// <summary>
/// <c>PUT /api/v1/sign-in-providers/{id}</c>.
/// </summary>
internal sealed class UpdateSignInProviderEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync);

    /// <summary>
    /// Changes a provider (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="id">The provider.</param>
    /// <param name="body">The provider as it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, 404, or 409 <c>concurrency</c> for another revision.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateSignInProviderRequestDto body,
        IRequestHandler<UpdateSignInProviderCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new UpdateSignInProviderCommand(id, body.Name, body.Issuer, body.ClientId, body.ClientSecret, body.Domains, body.IsEnabled ?? true, body.ReadDirectory(), body.Revision, body.ReadSaml()),
            cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToProblem();
    }
}
