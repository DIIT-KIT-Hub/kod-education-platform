namespace ODC.Modules.Identity.Auth.Sso.Commands.StartSso;

/// <summary>
/// Where a sign-in at a provider goes on.
/// </summary>
/// <param name="AuthorizationUrl">The provider's address to open in this tab.</param>
public sealed record SsoStartDto(string AuthorizationUrl);
