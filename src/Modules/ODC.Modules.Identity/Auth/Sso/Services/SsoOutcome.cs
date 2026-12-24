using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Whose account a proved person signs in to.
/// </summary>
/// <param name="User">The account, linked with the provider, or <see langword="null"/> when refused.</param>
/// <param name="Refusal">The refusal, when there is no account.</param>
internal sealed record SsoOutcome(User? User, SsoRefusal Refusal);
