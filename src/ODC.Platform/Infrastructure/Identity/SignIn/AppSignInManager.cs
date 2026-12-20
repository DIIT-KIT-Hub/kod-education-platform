using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.SignIn;

/// <summary>
/// Sign-in manager with three cabinet-specific rules:
/// a sign-in issues a JWT session (<see cref="JwtDefaults.AuthenticationScheme"/>) instead of the Identity cookie,
/// blocked accounts and accounts that await their activation (their password was reset: review R1-Z01) cannot sign in (or
/// keep their sessions), and two-factor authentication is mandatory —
/// after the password step every user is routed to the second factor, where users without an authenticator enroll one.
/// </summary>
internal sealed class AppSignInManager : SignInManager<User>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppSignInManager"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="contextAccessor">The HTTP context accessor.</param>
    /// <param name="claimsFactory">The claims factory.</param>
    /// <param name="optionsAccessor">The Identity options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="schemes">The authentication schemes.</param>
    /// <param name="confirmation">The account confirmation policy.</param>
    public AppSignInManager(
        UserManager<User> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<User> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
#pragma warning disable S6672 // The base class takes its own logger.
        ILogger<SignInManager<User>> logger,
#pragma warning restore S6672
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<User> confirmation)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        AuthenticationScheme = JwtDefaults.AuthenticationScheme;
    }

    /// <inheritdoc />
    public override async Task<bool> CanSignInAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user is { IsActive: true, AwaitsActivation: false } && await base.CanSignInAsync(user);
    }

    /// <inheritdoc />
    public override Task<bool> IsTwoFactorEnabledAsync(User user) => Task.FromResult(true);

    /// <inheritdoc />
    /// <remarks>
    /// Only opens the second step (two-factor is always on): the pending sign-in is bound to the stamp of the account the
    /// password was checked on, whatever the database holds by now (review R1-Z01).
    /// </remarks>
    protected override Task<SignInResult> SignInOrTwoFactorAsync(User user, bool isPersistent, string? loginProvider = null, bool bypassTwoFactor = false)
    {
        ArgumentNullException.ThrowIfNull(user);
        Context.Items[TwoFactorJwtHandler.StampItem] = user.SecurityStamp;
        return base.SignInOrTwoFactorAsync(user, isPersistent, loginProvider, bypassTwoFactor);
    }
}
