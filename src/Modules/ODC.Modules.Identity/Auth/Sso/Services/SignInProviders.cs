using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Saml.Dtos;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// What the slices of the administration of the providers share.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="directory">Asks the providers of OpenID Connect.</param>
/// <param name="probe">Asks the directories.</param>
/// <param name="buttons">The list of the sign-in page.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="emailOptions">The settings that name the public address of the cabinet.</param>
internal sealed class SignInProviders(MasterDbContext db, SsoDirectory directory, DirectoryProbe probe, SsoButtons buttons, IAuditLogger audit, IOptions<EmailOptions> emailOptions)
{
    /// <summary>The code of the refusal of a name another provider has.</summary>
    public const string NameTakenCode = "sign_in_provider_name_taken";

    /// <summary>The code of the refusal of a domain another provider has.</summary>
    public const string DomainTakenCode = "sign_in_provider_domain_taken";

    /// <summary>The code of the refusal of one provider too many.</summary>
    public const string LimitCode = "sign_in_provider_limit";

    /// <summary>The code of the refusal of a provider without a secret.</summary>
    public const string SecretRequiredCode = "sign_in_provider_secret";

    /// <summary>The code of the refusal of a provider that does not answer or answers for another issuer.</summary>
    public const string UnreachableCode = "sign_in_provider_unreachable";

    /// <summary>
    /// Gets the address to register at every provider of OpenID Connect.
    /// </summary>
    public string RedirectUri => SsoAddresses.RedirectUri(emailOptions.Value.SiteUrl);

    /// <summary>
    /// Gets what every provider of SAML 2.0 is told of the cabinet.
    /// </summary>
    public SamlServiceDto SamlService => SamlAddresses.Of(emailOptions.Value.SiteUrl);

    /// <summary>
    /// Names a provider for the audit trail.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The text.</returns>
    public static string Describe(IdentityProvider provider)
        => $"{NameOf(provider.Kind)} «{provider.Name}», {provider.Issuer}, домени: {string.Join(", ", provider.Domains.Select(static d => d.Domain).Order(StringComparer.Ordinal))}, {(provider.IsEnabled ? "увімкнено" : "вимкнено")}{DescribeCertificates(provider)}";

    /// <summary>
    /// Whether a provider of a kind gives the cabinet a secret. One of SAML 2.0 does not: its answers are signed, and nothing is
    /// asked of it by the server.
    /// </summary>
    /// <param name="kind">The kind of the provider.</param>
    /// <returns>The result.</returns>
    public static bool HasSecret(IdentityProviderKind kind) => kind != IdentityProviderKind.Saml;

    /// <summary>
    /// The refusal of a provider without a secret.
    /// </summary>
    /// <param name="kind">The kind of the provider.</param>
    /// <returns>The error.</returns>
    public static Error SecretRequired(IdentityProviderKind kind)
        => Error.Validation(
            kind == IdentityProviderKind.Directory
                ? Texts.T("Вкажіть пароль службового облікового запису. Після зміни адреси каталогу або самого запису його потрібно ввести знову.")
                : Texts.T("Вкажіть секрет клієнта. Після зміни адреси провайдера або ідентифікатора клієнта його потрібно ввести знову."),
            SecretRequiredCode);

    /// <summary>
    /// Reads the typed secret: that of a client without the spaces copied with it, a password exactly as it was typed.
    /// </summary>
    /// <param name="typed">The typed text.</param>
    /// <param name="kind">The kind of the provider.</param>
    /// <returns>The secret, or <see langword="null"/> when none was typed.</returns>
    public static string? ReadSecret(string? typed, IdentityProviderKind kind)
    {
        var secret = kind == IdentityProviderKind.Directory ? typed : typed?.Trim();
        return string.IsNullOrEmpty(secret) ? null : secret;
    }

    /// <summary>
    /// Asks a provider about to be offered to people, outside any transaction: a mistyped address is found here, not by them.
    /// </summary>
    /// <param name="provider">The provider as it is to be.</param>
    /// <param name="secret">Its secret.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    public async Task<Result> CheckAsync(IdentityProvider provider, string secret, CancellationToken cancellationToken)
    {
        if (provider.Kind == IdentityProviderKind.Directory)
        {
            var settings = new DirectorySettings(provider.BaseDn, provider.MailAttribute ?? DirectoryMailAttribute.Mail);
            return await probe.CheckAsync(provider.Issuer, new LdapAccount(provider.ClientIdentifier, secret), settings, cancellationToken);
        }

        if (provider.Kind == IdentityProviderKind.Saml)
        {
            return Result.Success();
        }

        return await directory.CheckAsync(provider.Issuer, cancellationToken)
            ? Result.Success()
            : Error.Validation(Texts.T("Провайдер не відповів або його документ OpenID Connect називає іншу адресу (issuer). Перевірте адресу; щоб зберегти налаштування без перевірки, вимкніть провайдера."), UnreachableCode);
    }

    /// <summary>
    /// Whether the operator lets the server connect to the address of a provider; that of an OpenID Connect provider is public
    /// and guarded otherwise.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>Success, or the refusal.</returns>
    public Result CheckHost(IdentityProvider provider)
        => provider.Kind == IdentityProviderKind.Directory ? probe.CheckHost(provider.Issuer) : Result.Success();

    /// <summary>
    /// Takes the lock of the administration of the providers until the transaction ends: their number and the domains are
    /// decided by one change at a time.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task<int> LockAsync(CancellationToken cancellationToken)
        => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended('identity-providers', 0))", cancellationToken);

    /// <summary>
    /// Loads a provider to change it, its row locked until the transaction ends: a sign-in linking an account waits, or the
    /// change sees its link.
    /// </summary>
    /// <param name="id">The provider.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The provider, or <see langword="null"/>.</returns>
    public async Task<IdentityProvider?> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM identity_providers WHERE id = {id} FOR UPDATE", cancellationToken);
        return await db.IdentityProviders.Include(static p => p.Domains).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    /// <summary>
    /// Removes the links of a provider that it no longer vouches for.
    /// </summary>
    /// <param name="provider">The provider as it becomes.</param>
    /// <param name="all">Whether every link goes: the provider is deleted, or its identifiers are other people's now (another
    /// issuer or client).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of the links removed.</returns>
    public async Task<int> UnlinkAsync(IdentityProvider provider, bool all, CancellationToken cancellationToken)
    {
        var name = provider.LoginProvider;
        var links = db.UserLogins.Where(l => l.LoginProvider == name);
        if (all)
        {
            return await links.ExecuteDeleteAsync(cancellationToken);
        }

        var people = await links.Join(db.Users, static l => l.UserId, static u => u.Id, static (l, u) => new { u.Id, u.Email }).ToListAsync(cancellationToken);
        var gone = people.Where(p => !provider.VouchesFor(p.Email)).Select(static p => p.Id).ToList();
        return gone.Count == 0 ? 0 : await links.Where(l => gone.Contains(l.UserId)).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Saves a provider with its audit entry.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="unlinked">The links removed with the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SaveAsync(IdentityProvider provider, string action, int unlinked, CancellationToken cancellationToken)
    {
        var details = unlinked == 0 ? Describe(provider) : $"{Describe(provider)}; від'єднано облікових записів: {unlinked}";
        Revisions.CountParts<IdentityProvider, IdentityProviderDomain>(db, provider, static p => p.Name);
        audit.Add(action, nameof(IdentityProvider), provider.Id.ToString(), details, AuditTrail.Platform);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Runs a change of the providers in a transaction and names the refusal of a taken name or domain.
    /// </summary>
    /// <typeparam name="T">What the change returns.</typeparam>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<Result<T>> RunAsync<T>(Func<CancellationToken, Task<Result<T>>> change, CancellationToken cancellationToken)
    {
        try
        {
            var result = await ModelRules.InTransactionAsync(
                db,
                async ct =>
                {
                    // The transaction may run again after a broken connection: nothing of the attempt before it stays.
                    audit.Discard();
                    db.DiscardChanges();
                    await LockAsync(ct);
                    return await change(ct);
                },
                cancellationToken);
            buttons.Forget();
            return result;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, IdentityProviderConfiguration.NameIndex))
        {
            return Error.Conflict(Texts.T("Провайдер із такою назвою вже є. Оберіть іншу назву."), NameTakenCode);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, IdentityProviderConfiguration.DomainIndex))
        {
            return Error.Conflict(Texts.T("Один із доменів уже належить іншому провайдеру: домен може мати лише одного."), DomainTakenCode);
        }
    }

    /// <summary>
    /// Names the certificates of a SAML provider for the audit trail: whose signature was accepted since when is what an
    /// investigation asks first.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The text, empty for a provider of another kind.</returns>
    private static string DescribeCertificates(IdentityProvider provider)
        => provider.Kind == IdentityProviderKind.Saml
            ? $", сертифікати SHA-256: {string.Join(", ", SamlCertificateDto.Of(provider.ListSamlCertificates()).Select(static c => c.Thumbprint))}"
            : string.Empty;

    /// <summary>
    /// Names a kind for the audit trail.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The text.</returns>
    private static string NameOf(IdentityProviderKind kind) => kind switch
    {
        IdentityProviderKind.Directory => "Каталог",
        IdentityProviderKind.Saml => "Провайдер SAML",
        _ => "Провайдер",
    };
}
