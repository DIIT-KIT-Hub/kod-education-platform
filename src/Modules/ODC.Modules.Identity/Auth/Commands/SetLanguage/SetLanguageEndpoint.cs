using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SetLanguage;

/// <summary>
/// <c>PUT /api/v1/auth/language</c> for a signed-in person and <c>POST /api/v1/auth/language</c> for a visitor of a public page.
/// </summary>
internal sealed class SetLanguageEndpoint : IEndpoint
{
    /// <summary>
    /// The address of both.
    /// </summary>
    private const string Address = "language";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapPut(Address, SaveAsync)
            .WorksDuringMaintenance("the language of the page that tells of the maintenance");

        // A POST: the general limits count it among the anonymous requests of the sign-in.
        group.MapPost(Address, Remember)
            .AllowAnonymous()
            .WorksDuringMaintenance("the language of the page that tells of the maintenance");
    }

    /// <summary>
    /// Changes the interface language of the signed-in person: saved in the profile with the tokens re-issued, so the new
    /// language applies at once, and remembered in this browser.
    /// </summary>
    /// <remarks>
    /// Safe to continue this browser's sign-in (review R1-Z01): the language changes no security stamp, so the
    /// family is renewed only under the very stamp the request was authenticated under; a sign-in an administrator ended meanwhile is not
    /// continued (<c>JwtAuthenticationHandler</c>).
    /// </remarks>
    /// <param name="language">The language.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> SaveAsync(
        LanguageRequestDto language,
        IRequestHandler<SetLanguageCommand, Result> handler,
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (Languages.Normalize(language.Language) is not { } code)
        {
            return Unknown();
        }

        var saved = await handler.HandleAsync(new SetLanguageCommand(code), cancellationToken);
        if (!saved.IsSuccess)
        {
            return saved.Error.ToProblem();
        }

        if (await userManager.GetUserAsync(context.User) is { } user)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        LanguageCultureProvider.Remember(context.Response, code);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Remembers the language of the public pages in this browser and does nothing else: it reads no account, writes no row
    /// and issues no token, whoever asks.
    /// </summary>
    /// <param name="language">The language.</param>
    /// <param name="context">The request.</param>
    /// <returns>204.</returns>
    private static Results<NoContent, ProblemHttpResult> Remember(LanguageRequestDto language, HttpContext context)
    {
        if (Languages.Normalize(language.Language) is not { } code)
        {
            return Unknown();
        }

        LanguageCultureProvider.Remember(context.Response, code);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// The answer to a language the interface does not have.
    /// </summary>
    /// <returns>400.</returns>
    private static ProblemHttpResult Unknown()
        => Error.Validation(Texts.T("Такої мови інтерфейсу немає. Оберіть українську або англійську.")).ToProblem();
}
