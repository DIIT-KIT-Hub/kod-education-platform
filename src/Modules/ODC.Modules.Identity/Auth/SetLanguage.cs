using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Kernel;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth;

/// <summary>
/// Changes the interface language: remembered in this browser and, for a signed-in user, saved in the profile with the
/// tokens re-issued so the new language applies at once.
/// </summary>
public static class SetLanguage
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Language">A supported language code (<see cref="Languages"/>).</param>
    [NoPermission("A step of the sign-in or of the own account.")]
    public sealed record Command(string Language) : ICommand<Result>;

    /// <summary>
    /// Saves the language in the current user's profile.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="currentUser">The current user.</param>
    internal sealed class Handler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var user = currentUser.Id is { } me ? await db.Users.FirstOrDefaultAsync(u => u.Id == me, cancellationToken) : null;
            if (user is null)
            {
                return Error.Unauthorized();
            }

            return await DomainErrors.GuardAsync(async () =>
            {
                user.SetLanguage(request.Language);
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            });
        }
    }

    /// <summary>
    /// <c>PUT /api/v1/auth/language</c> (also before signing in).
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPut("language", HandleAsync).AllowAnonymous();

        /// <summary>
        /// Changes the interface language: remembered in this browser and, for a signed-in user, saved in the profile with
        /// the tokens re-issued so the new language applies at once.
        /// </summary>
        /// <param name="language">The language.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="context">The HTTP context.</param>
        /// <param name="userManager">The user manager.</param>
        /// <param name="signInManager">The sign-in manager.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            LanguageRequest language,
            IRequestHandler<Command, Result> handler,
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
                var saved = await handler.HandleAsync(new Command(code), cancellationToken);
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
}
