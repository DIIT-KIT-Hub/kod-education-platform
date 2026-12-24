namespace ODC.Modules.Identity.Auth.Sso.Dtos;

/// <summary>
/// A provider as the platform's administrator sees it; its secret is never shown.
/// </summary>
/// <param name="Id">The provider.</param>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet.</param>
/// <param name="Domains">The e-mail domains, in the alphabetical order.</param>
/// <param name="IsEnabled">Whether people sign in with it.</param>
/// <param name="LinkedAccounts">How many accounts are linked with it.</param>
/// <param name="CreatedAt">When it was set up.</param>
public sealed record SignInProviderDto(
    Guid Id,
    string Name,
    string Issuer,
    string ClientId,
    IReadOnlyList<string> Domains,
    bool IsEnabled,
    int LinkedAccounts,
    DateTimeOffset CreatedAt);
