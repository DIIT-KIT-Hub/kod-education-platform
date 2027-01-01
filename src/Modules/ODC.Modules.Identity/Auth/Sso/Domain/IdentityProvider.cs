using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Saml.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Auth.Sso.Domain;

/// <summary>
/// A provider an organization signs its people in with — of OpenID Connect or SAML 2.0 (Entra ID, Google Workspace, Keycloak …)
/// or a directory that checks its own password (Active Directory, OpenLDAP …): it proves who a person is in place of the cabinet's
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
    /// <param name="directory">What a directory has besides.</param>
    /// <param name="saml">What a SAML provider has besides; without either this is an OpenID Connect provider.</param>
    /// <exception cref="DomainException">A value breaks a rule.</exception>
    public IdentityProvider(
        string name,
        string issuer,
        string? clientId,
        IReadOnlyCollection<string> domains,
        bool isEnabled,
        DirectorySettings? directory = null,
        SamlSettings? saml = null)
    {
        Kind = KindOf(directory, saml);
        Set(name, issuer, clientId, domains, isEnabled, directory, saml);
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
    /// (<see cref="LdapServer.Address"/>), of a SAML provider its entity ID.</summary>
    public string Issuer { get; private set; } = string.Empty;

    /// <summary>Gets the identifier the provider gave the cabinet; of a directory the name of the service account, of a SAML
    /// provider nothing: it knows the cabinet by the cabinet's own entity ID.</summary>
    public string ClientIdentifier { get; private set; } = string.Empty;

    /// <summary>Gets the client secret, or the password of the service account, encrypted with Data Protection; a SAML provider has none.</summary>
    [AuditMask]
    public string Secret { get; private set; } = string.Empty;

    /// <summary>Gets the entry of a directory under which the people are looked for.</summary>
    public string? BaseDn { get; private set; }

    /// <summary>Gets the attribute of a directory with the e-mail address.</summary>
    public DirectoryMailAttribute? MailAttribute { get; private set; }

    /// <summary>Gets the address of a SAML provider the browser takes the request to.</summary>
    public string? SamlSsoUrl { get; private set; }

    /// <summary>Gets the certificates whose keys may sign the answers of a SAML provider: base64, a line each
    /// (<see cref="ListSamlCertificates"/>). They are public.</summary>
    public string? SamlCertificates { get; private set; }

    /// <summary>Gets the attribute of a SAML provider with the identifier of a person, or nothing for the persistent
    /// <c>NameID</c>.</summary>
    public string? SamlSubjectAttribute { get; private set; }

    /// <summary>Gets the attribute of a SAML provider with the e-mail address, or nothing for the <c>NameID</c>.</summary>
    public string? SamlEmailAttribute { get; private set; }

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
    /// <param name="address">The issuer, the address of a directory, or the entity ID of a SAML provider.</param>
    /// <param name="kind">The kind of the provider.</param>
    /// <returns>The address as it is kept.</returns>
    /// <exception cref="DomainException">The address breaks a rule.</exception>
    public static string AddressOf(string? address, IdentityProviderKind kind)
    {
        if (kind == IdentityProviderKind.OpenIdConnect)
        {
            return ProviderAddress.NormalizeIssuer(address);
        }

        if (kind == IdentityProviderKind.Saml)
        {
            return ProviderAddress.NormalizeEntityId(address);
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
    /// <param name="saml">What a SAML provider has besides.</param>
    /// <exception cref="DomainException">A value breaks a rule.</exception>
    public void Set(
        string name,
        string issuer,
        string? clientId,
        IReadOnlyCollection<string> domains,
        bool isEnabled,
        DirectorySettings? directory = null,
        SamlSettings? saml = null)
    {
        ArgumentNullException.ThrowIfNull(domains);
        if (Kind != KindOf(directory, saml))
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
        if (directory is not null)
        {
            ClientIdentifier = Guard.Text(clientId, ClientIdMaxLength, "Службовий обліковий запис");
            BaseDn = Guard.Text(directory.BaseDn, DirectorySettings.BaseDnMaxLength, "Базовий DN");
            MailAttribute = directory.MailAttribute;
        }
        else if (saml is not null)
        {
            SetSaml(saml);
        }
        else
        {
            ClientIdentifier = Guard.Text(clientId, ClientIdMaxLength, "Ідентифікатор клієнта");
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
    /// Lists the certificates whose keys may sign the answers of a SAML provider.
    /// </summary>
    /// <returns>The certificates in base64; none for a provider of another kind.</returns>
    public IReadOnlyList<string> ListSamlCertificates() => SamlCertificates?.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>
    /// Whether the provider vouches for an address.
    /// </summary>
    /// <param name="email">The address in the form the accounts keep.</param>
    /// <returns><see langword="true"/> when its domain is one of the provider's, exactly (a subdomain is another one).</returns>
    public bool VouchesFor(string? email) => IdentityProviderDomain.Of(email) is { } domain && _domains.Exists(d => d.Domain == domain);

    /// <summary>
    /// The kind a provider with these settings has.
    /// </summary>
    /// <param name="directory">What a directory has besides.</param>
    /// <param name="saml">What a SAML provider has besides.</param>
    /// <returns>The kind.</returns>
    private static IdentityProviderKind KindOf(DirectorySettings? directory, SamlSettings? saml)
    {
        if (directory is not null)
        {
            return IdentityProviderKind.Directory;
        }

        return saml is null ? IdentityProviderKind.OpenIdConnect : IdentityProviderKind.Saml;
    }

    /// <summary>
    /// Changes what a SAML provider has besides.
    /// </summary>
    /// <param name="saml">The settings.</param>
    /// <exception cref="DomainException">A value breaks a rule.</exception>
    private void SetSaml(SamlSettings saml)
    {
        var certificates = saml.Certificates.Select(SamlCertificate.Normalize).Distinct(StringComparer.Ordinal).ToList();
        if (certificates.Count is 0 or > SamlSettings.MaxCertificates)
        {
            throw new DomainException(Texts.T("Вкажіть від 1 до {0} сертифікатів підпису провайдера.", SamlSettings.MaxCertificates));
        }

        SamlSsoUrl = ProviderAddress.NormalizeBrowserAddress(saml.SsoUrl);
        SamlCertificates = string.Join('\n', certificates);
        SamlSubjectAttribute = Guard.OptionalText(saml.SubjectAttribute, SamlSettings.AttributeMaxLength, "Атрибут незмінного ідентифікатора");
        SamlEmailAttribute = Guard.OptionalText(saml.EmailAttribute, SamlSettings.AttributeMaxLength, "Атрибут електронної пошти");

        // One NameID has one format: it cannot be both the identifier that never changes and the address, which may.
        if (SamlSubjectAttribute is null && SamlEmailAttribute is null)
        {
            throw new DomainException(Texts.T("Вкажіть атрибут електронної пошти або атрибут незмінного ідентифікатора: один NameID не може бути і тим, і тим."));
        }
    }
}
