using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.CreateSignInProvider;

/// <summary>
/// Sets a provider up. Whoever runs it signs the people of its domains in, so it needs a fresh confirmation with a second
/// factor.
/// </summary>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet.</param>
/// <param name="ClientSecret">The secret the provider gave the cabinet.</param>
/// <param name="Domains">The e-mail domains.</param>
/// <param name="IsEnabled">Whether people sign in with it.</param>
/// <param name="Directory">What a directory has besides.</param>
/// <param name="Saml">What a SAML provider has besides; without either an OpenID Connect provider is set up.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record CreateSignInProviderCommand(
    string Name,
    string Issuer,
    string? ClientId,
    string? ClientSecret,
    IReadOnlyList<string> Domains,
    bool IsEnabled,
    DirectorySettings? Directory = null,
    SamlSettings? Saml = null) : ICommand<Result<Guid>>;
