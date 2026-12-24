namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;

/// <summary>
/// A provider as the sign-in page offers it: its name alone, neither its address nor its domains.
/// </summary>
/// <param name="Id">The provider.</param>
/// <param name="Name">The name on the button.</param>
public sealed record SsoProviderDto(Guid Id, string Name);
