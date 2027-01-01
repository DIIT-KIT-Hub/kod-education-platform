using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;

/// <summary>
/// Changes a provider; the links it no longer vouches for go with the change.
/// </summary>
/// <param name="Id">The provider.</param>
/// <param name="Name">The name on the button of the sign-in page.</param>
/// <param name="Issuer">The issuer.</param>
/// <param name="ClientId">The identifier the provider gave the cabinet.</param>
/// <param name="ClientSecret">A new secret, or nothing to keep the former one.</param>
/// <param name="Domains">The e-mail domains.</param>
/// <param name="IsEnabled">Whether people sign in with it.</param>
/// <param name="Directory">What a directory has besides; the kind never changes.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
/// <param name="Saml">What a SAML provider has besides; the kind never changes.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record UpdateSignInProviderCommand(
    Guid Id,
    string Name,
    string Issuer,
    string? ClientId,
    string? ClientSecret,
    IReadOnlyList<string> Domains,
    bool IsEnabled,
    DirectorySettings? Directory = null,
    string? Revision = null,
    SamlSettings? Saml = null) : ICommand<Result<Guid>>;
