using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Auth.Sso.Domain;

/// <summary>
/// An e-mail domain a provider vouches for; a domain belongs to one provider.
/// </summary>
public sealed class IdentityProviderDomain : Entity
{
    /// <summary>The longest domain (RFC 1035).</summary>
    public const int MaxLength = 253;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityProviderDomain"/> class.
    /// </summary>
    /// <param name="providerId">The provider.</param>
    /// <param name="domain">The domain, checked by <see cref="Normalize"/>.</param>
    internal IdentityProviderDomain(Guid providerId, string domain)
    {
        ProviderId = providerId;
        Domain = domain;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityProviderDomain"/> class for EF Core.
    /// </summary>
    private IdentityProviderDomain() => Domain = string.Empty;

    /// <summary>Gets the provider.</summary>
    public Guid ProviderId { get; private set; }

    /// <summary>Gets the domain in the form the addresses of the accounts have (<see cref="EmailAddress"/>).</summary>
    public string Domain { get; private set; }

    /// <summary>
    /// The domain of an address.
    /// </summary>
    /// <param name="email">The address in the form the accounts keep.</param>
    /// <returns>The domain, or <see langword="null"/> without one.</returns>
    public static string? Of(string? email)
    {
        var at = email?.LastIndexOf('@') ?? -1;
        return at > 0 && at < email!.Length - 1 ? email[(at + 1)..] : null;
    }

    /// <summary>
    /// Reads a domain a person typed: by the very rule of the accounts' addresses, so the two compare as texts.
    /// </summary>
    /// <param name="value">The domain.</param>
    /// <returns>The domain, lower case and in its ASCII form.</returns>
    /// <exception cref="DomainException">It is no domain of an address.</exception>
    public static string Normalize(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var domain = text.Contains('@', StringComparison.Ordinal) ? null : Of(EmailAddress.Normalize("name@" + text));
        return domain is { Length: <= MaxLength } && domain.Contains('.', StringComparison.Ordinal)
            ? domain
            : throw new DomainException(Texts.T("«{0}» не є доменом електронної пошти. Вкажіть, наприклад, company.ua — без «@» і адреси скриньки.", text.Length > 64 ? text[..64] + "…" : text));
    }
}
