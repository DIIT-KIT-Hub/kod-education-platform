using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SetLanguage;

/// <summary>
/// <c>PUT /api/v1/auth/language</c> (also before signing in).
/// </summary>
internal sealed class SetLanguageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPut("language", HandleAsync).AllowAnonymous();

    /// <summary>
    /// Changes the interface language: remembered in this browser and, for a signed-in user, saved in the profile with
    /// the tokens re-issued so the new language applies at once.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the language changes no security stamp, so the
    /// family is renewed only under the very stamp the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="language">The language.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="context">The HTTP context.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        LanguageRequestDto language,
        IRequestHandler<SetLanguageCommand, Result> handler,
        HttpContext context,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        CancellationToken cancellationToken)
    {
        if (Languages.Normalize(language.Language) is not { } code)
        {
            return Error.Validation(Texts.T("Непідтримувана мова інтерфейсу.")).ToProblem();
        }

        if (context.User.UserId is not null)
        {
            var saved = await handler.HandleAsync(new SetLanguageCommand(code), cancellationToken);
            if (!saved.IsSuccess)
            {
                return saved.Error.ToProblem();
            }

            if (await userManager.GetUserAsync(context.User) is { } user)
            {
                await signInManager.RefreshSignInAsync(user);
            }
        }

        LanguageCultureProvider.Remember(context.Response, code);
        return TypedResults.NoContent();
    }
}
