namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Whom a provider's token proves.
/// </summary>
/// <param name="Subject">The person's identifier at the provider, which never changes nor goes to another person.</param>
/// <param name="Email">Their address as the provider vouches for it, in the form the accounts keep.</param>
internal sealed record SsoIdentity(string Subject, string Email);
