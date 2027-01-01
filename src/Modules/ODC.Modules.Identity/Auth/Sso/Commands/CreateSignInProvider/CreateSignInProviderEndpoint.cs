using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CreateSignInProvider;

/// <summary>
/// <c>POST /api/v1/sign-in-providers</c>.
/// </summary>
internal sealed class CreateSignInProviderEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Sets a provider up (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="body">The provider.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        SignInProviderRequestDto body,
        IRequestHandler<CreateSignInProviderCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new CreateSignInProviderCommand(body.Name, body.Issuer, body.ClientId, body.ClientSecret, body.Domains, body.IsEnabled ?? true, body.ReadDirectory(), body.ReadSaml()),
            cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/sign-in-providers/{id}");
}
