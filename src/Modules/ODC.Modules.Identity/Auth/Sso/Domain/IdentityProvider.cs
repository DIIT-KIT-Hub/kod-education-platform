using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Auth.Sso.Domain;

/// <summary>
/// A provider an organization signs its people in with — of OpenID Connect (Entra ID, Google Workspace, Keycloak …) or a
/// directory that checks its own password (Active Directory, OpenLDAP …): it proves who a person is in place of the cabinet's
/// password, and only for the e-mail domains given to it. The second factor stays the cabinet's own.
/// </summary>
public sealed class IdentityProvider : AuditableEntity
{
    /// <summary>The most providers the cabinet has.</summary>
    public const int MaxProviders = 10;

    /// <summary>The most domains of one provider.</summary>
    public const int MaxDomains = 20;

    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The longest client identifier.</summary>
    public const int ClientIdMaxLength = 256;

    /// <summary>The longest client secret as it is typed.</summary>
    public const int ClientSecretMaxLength = 512;

    /// <summary>The longest protected client secret.</summary>
    public const int SecretMaxLength = 2048;

    /// <summary>
    /// The domains.
    /// </summary>
    private readonly List<IdentityProviderDomain> _domains = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityProvider"/> class.
    /// </summary>
    /// <param name="name">The name on the button of the sign-in page.</param>
    /// <param name="issuer">The issuer.</param>
    /// <param name="clientId">The identifier the provider gave the cabinet.</param>
    /// <param name="domains">The e-mail domains.</param>
    /// <param name="isEnabled">Whether people sign in with it.</param>
    /// <param name="directory">What a directory has besides; without it this is an OpenID Connect provider.</param>
    /// <exception cref="DomainException">A value breaks a rule.</exception>
    public IdentityProvider(string name, string issuer, string clientId, IReadOnlyCollection<string> domains, bool isEnabled, DirectorySettings? directory = null)
    {
        Kind = directory is null ? IdentityProviderKind.OpenIdConnect : IdentityProviderKind.Directory;
        Set(name, issuer, clientId, domains, isEnabled, directory);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityProvider"/> class for EF Core.
    /// </summary>
    private IdentityProvider()
    {
    }

    /// <summary>Gets the kind; it never changes.</summary>
    public IdentityProviderKind Kind { get; private set; }

    /// <summary>Gets the name on the button of the sign-in page.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the issuer, exactly as the provider writes it into its tokens; of a directory its address
    /// (<see cref="LdapServer.Address"/>).</summary>
    public string Issuer { get; private set; } = string.Empty;

    /// <summary>Gets the identifier the provider gave the cabinet; of a directory the name of the service account.</summary>
    public string ClientIdentifier { get; private set; } = string.Empty;

    /// <summary>Gets the client secret, or the password of the service account, encrypted with Data Protection.</summary>
    [AuditMask]
    public string Secret { get; private set; } = string.Empty;

    /// <summary>Gets the entry of a directory under which the people are looked for.</summary>
    public string? BaseDn { get; private set; }

    /// <summary>Gets the attribute of a directory with the e-mail address.</summary>
    public DirectoryMailAttribute? MailAttribute { get; private set; }

    /// <summary>Gets a value indicating whether people sign in with it.</summary>
    public bool IsEnabled { get; private set; }

    /// <summary>Gets the e-mail domains it vouches for.</summary>
    public IReadOnlyCollection<IdentityProviderDomain> Domains => _domains;

    /// <summary>
    /// Gets the name of the provider in the links of the accounts (<c>user_logins.login_provider</c>).
    /// </summary>
    public string LoginProvider => LoginProviderOf(Id);

    /// <summary>
    /// The name a provider has in the links of the accounts.
    /// </summary>
    /// <param name="id">The provider.</param>
    /// <returns>The name.</returns>
    public static string LoginProviderOf(Guid id) => id.ToString();

    /// <summary>
    /// Reads the address a person typed.
    /// </summary>
    /// <param name="address">The issuer, or the address of a directory.</param>
    /// <param name="kind">The kind of the provider.</param>
    /// <returns>The address as it is kept.</returns>
    /// <exception cref="DomainException">The address breaks a rule.</exception>
    public static string AddressOf(string? address, IdentityProviderKind kind)
    {
        if (kind == IdentityProviderKind.OpenIdConnect)
        {
            return ProviderAddress.NormalizeIssuer(address);
        }

        return LdapServer.Find(address)?.Address
            ?? throw new DomainException(Texts.T("Вкажіть адресу каталогу: ldaps:// або ldap:// (тоді TLS вмикає StartTLS) і доменне ім'я сервера, без порту."));
    }

    /// <summary>
    /// Changes what a person sets; the secret apart (<see cref="SetSecret"/>).
    /// </summary>
    /// <param name="name">The name on the button of the sign-in page.</param>
    /// <param name="issuer">The issuer.</param>
    /// <param name="clientId">The identifier the provider gave the cabinet.</param>
    /// <param name="domains">The e-mail domains.</param>
    /// <param name="isEnabled">Whether people sign in with it.</param>
    /// <param name="directory">What a directory has besides.</param>
    /// <exception cref="DomainException">A value breaks a rule.</exception>
    public void Set(string name, string issuer, string clientId, IReadOnlyCollection<string> domains, bool isEnabled, DirectorySettings? directory = null)
    {
        ArgumentNullException.ThrowIfNull(domains);
        if (Kind != (directory is null ? IdentityProviderKind.OpenIdConnect : IdentityProviderKind.Directory))
        {
            throw new DomainException(Texts.T("Вид провайдера не змінюється. Створіть нового провайдера, а цього видаліть."));
        }

        var chosen = domains.Select(IdentityProviderDomain.Normalize).Distinct(StringComparer.Ordinal).ToList();
        if (chosen.Count is 0 or > MaxDomains)
        {
            throw new DomainException(Texts.T("Вкажіть від 1 до {0} доменів електронної пошти.", MaxDomains));
        }

        Name = Guard.Text(name, NameMaxLength, "Назва провайдера");
        Issuer = AddressOf(issuer, Kind);
        if (directory is null)
        {
            ClientIdentifier = Guard.Text(clientId, ClientIdMaxLength, "Ідентифікатор клієнта");
        }
        else
        {
            ClientIdentifier = Guard.Text(clientId, ClientIdMaxLength, "Службовий обліковий запис");
            BaseDn = Guard.Text(directory.BaseDn, DirectorySettings.BaseDnMaxLength, "Базовий DN");
            MailAttribute = directory.MailAttribute;
        }

        IsEnabled = isEnabled;

        // A domain that stays keeps its row, so only what changed is written.
        _domains.RemoveAll(d => !chosen.Contains(d.Domain, StringComparer.Ordinal));
        var added = chosen.Where(domain => !_domains.Exists(d => d.Domain == domain)).ToList();
        _domains.AddRange(added.ConvertAll(domain => new IdentityProviderDomain(Id, domain)));
    }

    /// <summary>
    /// Gives it the client secret.
    /// </summary>
    /// <param name="protectedSecret">The secret, encrypted.</param>
    public void SetSecret(string protectedSecret) => Secret = protectedSecret;

    /// <summary>
    /// Whether the provider vouches for an address.
    /// </summary>
    /// <param name="email">The address in the form the accounts keep.</param>
    /// <returns><see langword="true"/> when its domain is one of the provider's, exactly (a subdomain is another one).</returns>
    public bool VouchesFor(string? email) => IdentityProviderDomain.Of(email) is { } domain && _domains.Exists(d => d.Domain == domain);
}
