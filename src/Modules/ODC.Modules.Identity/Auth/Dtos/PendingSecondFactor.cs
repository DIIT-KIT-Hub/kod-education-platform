using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// A pending sign-in held by the request that checks its second factor (<see cref="Services.SignInFlow.HoldAsync"/>).
/// </summary>
/// <param name="User">The user who passed the password step.</param>
/// <param name="Token">The <c>2fa+jwt</c> token of the pending sign-in.</param>
/// <param name="Stamp">The security stamp the pending sign-in is bound to (the account's when the password was checked, or
/// the one this very request set by enrolling the authenticator). <paramref name="User"/> may be read again while the
/// second factor is checked, so its own stamp tells nothing: the sign-in goes on only while both are the same (review
/// R1-Z01, <see cref="Services.SignInFlow.StandsAsync"/>).</param>
/// <param name="Provider">The identifier of the organization's provider or directory that took the place of the password
/// (<see cref="Sso.Domain.IdentityProvider.LoginProvider"/>), or <see langword="null"/> after the cabinet's own password.</param>
internal sealed record PendingSecondFactor(User User, PendingSignInToken Token, string Stamp, string? Provider = null);
