using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;

/// <summary>
/// <c>POST /api/v1/sign-in-providers/directory-check</c>.
/// </summary>
internal sealed class CheckSignInDirectoryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("directory-check", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Checks the connection to a directory as its service account (needs a fresh confirmation with the second factor).
    /// </summary>
    /// <param name="body">The settings.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, or 400 with what is wrong.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        CheckSignInDirectoryRequestDto body,
        IRequestHandler<CheckSignInDirectoryCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new CheckSignInDirectoryCommand(body.ProviderId, body.Address, body.BindDn, body.Password, new DirectorySettings(body.BaseDn, body.MailAttribute ?? DirectoryMailAttribute.Mail)),
            cancellationToken)).ToNoContent();
}
