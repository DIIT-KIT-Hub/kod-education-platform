using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Persistence;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Decides whose account a person proved by a provider signs in to: the one linked with their identifier there, else the one
/// that has their proved address, which is linked then; a link counts only while the account's address is in a domain the
/// provider vouches for. An account is never made, a platform administrator never signs in
/// this way — whoever runs a provider must not become the administrator of the cabinet —, and whatever is not plainly right
/// is refused.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="userManager">The user manager.</param>
/// <param name="saves">Saves the account.</param>
/// <param name="permissions">What the account holds in every organization.</param>
/// <param name="activations">The activation requests of the address.</param>
/// <param name="lane">The passwords hashed at once.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="outbox">Queues the notice to the owner.</param>
/// <param name="emailOptions">The e-mail settings (the address of the cabinet).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SsoAccounts(
    MasterDbContext db,
    UserManager<User> userManager,
    AccountSaves saves,
    IAccountPermissions permissions,
    IActivationRequests activations,
    PasswordLane lane,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The primary key of the links: one identifier of a provider leads to one account.
    /// </summary>
    private const string LinkKey = "pk_user_logins";

    /// <summary>
    /// Finds the account of a person, links it with the provider the first time and activates one that has no password yet.
    /// </summary>
    /// <param name="provider">The provider with its domains.</param>
    /// <param name="identity">The proved person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or the refusal.</returns>
    public async Task<SsoOutcome> FindAsync(IdentityProvider provider, SsoIdentity identity, CancellationToken cancellationToken)
    {
        var linked = await userManager.FindByLoginAsync(provider.LoginProvider, identity.Subject);
        if ((linked ?? await userManager.FindByEmailAsync(identity.Email)) is not { } user)
        {
            var hash = AccountActivationService.HashEmail(userManager.NormalizeEmail(identity.Email) ?? identity.Email);
            await audit.WriteAsync(AuditActions.SignInFailed, null, "sha256:" + hash[..16], $"Вхід через «{provider.Name}»: немає облікового запису", CancellationToken.None);
            return new SsoOutcome(null, SsoRefusal.NoAccount);
        }

        if (!user.IsActive)
        {
            return await RefuseAsync(user, provider, "обліковий запис заблоковано");
        }

        // The link of an account whose address moved to a domain the provider does not vouch for opens nothing any more: whoever
        // runs that provider must not go on opening the first step of a person of another organization (review R1-E01).
        if (linked is not null && !provider.VouchesFor(user.Email))
        {
            return await RefuseAsync(user, provider, "адреса облікового запису вже не належить доменам провайдера");
        }

        try
        {
            if ((await permissions.GetCompleteUnionAsync(user.Id, cancellationToken)).Contains(Permissions.Administration.AllOrganizations))
            {
                return await RefuseAsync(user, provider, "адміністратор платформи входить лише з паролем або ключем доступу");
            }
        }
        catch (OrganizationUnavailableException)
        {
            // Whether the person administers the platform is not known, so nobody is let in.
            return new SsoOutcome(null, SsoRefusal.Unavailable);
        }

        if (linked is not null && !user.AwaitsActivation)
        {
            return new SsoOutcome(user, SsoRefusal.Failed);
        }

        // The provider proved the address of its token, not another one the account has: that one it neither links nor activates.
        if (!HasAddress(user, identity))
        {
            return await RefuseAsync(user, provider, "адреса облікового запису інша, ніж підтвердив провайдер");
        }

        // An address its owner never proved here may be somebody else's: linking would let the person of the provider into an
        // account another one made ready for them. An activation proves it.
        if (!user.AwaitsActivation && !user.EmailConfirmed)
        {
            return await RefuseAsync(user, provider, "адресу облікового запису не підтверджено");
        }

        return await LinkAsync(user, provider, identity, cancellationToken);
    }

    /// <summary>
    /// Whether the account has the address the provider proved.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="identity">The proved person.</param>
    /// <returns>The result.</returns>
    private bool HasAddress(User user, SsoIdentity identity)
        => string.Equals(user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email), userManager.NormalizeEmail(identity.Email), StringComparison.Ordinal);

    /// <summary>
    /// Links the account with the person's identifier and activates it when it has no password, in one save.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="identity">The proved person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or the refusal.</returns>
    private async Task<SsoOutcome> LinkAsync(User user, IdentityProvider provider, SsoIdentity identity, CancellationToken cancellationToken)
    {
        string? hash = null;
        if (user.AwaitsActivation)
        {
            // A hash is slow on purpose, so it takes a turn like every password of an anonymous request.
            using var turn = await lane.EnterAsync(cancellationToken);
            if (turn is null)
            {
                return new SsoOutcome(null, SsoRefusal.Unavailable);
            }

            // A password nobody knows: an account without one awaits its activation, and this one was just activated.
            hash = userManager.PasswordHasher.HashPassword(user, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        }

        IdentityResult saved;
        try
        {
            // Not the request's token: what is linked is told to the owner and audited whole.
            saved = await saves.SaveInTransactionAsync(user, _ => SaveAsync(user, provider, identity, hash), CancellationToken.None);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, LinkKey))
        {
            // Another request linked the identifier with another account meanwhile.
            saved = AccountSaves.Refused;
        }

        if (saved.Succeeded)
        {
            return new SsoOutcome(user, SsoRefusal.Failed);
        }

        outbox.Discard();
        audit.Discard();
        db.DiscardChanges();
        return await RefuseAsync(user, provider, "обліковий запис уже пов'язано з іншою людиною в провайдера або його щойно змінено");
    }

    /// <summary>
    /// One attempt of <see cref="LinkAsync"/>: under the locks of the provider, the address and the account it decides again
    /// on what the database holds, then writes the link, the activation, their entries and the notice at once.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="identity">The proved person.</param>
    /// <param name="hash">The hash of the password nobody knows, when the account awaited its activation.</param>
    /// <returns>The outcome of the save.</returns>
    private async Task<IdentityResult> SaveAsync(User user, IdentityProvider provider, SsoIdentity identity, string? hash)
    {
        outbox.Discard();
        audit.Discard();
        if (!await StandsAsync(provider, identity))
        {
            return AccountSaves.Refused;
        }

        await activations.LockAddressAsync(identity.Email, CancellationToken.None);
        var id = user.Id;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM users WHERE id = {id} FOR UPDATE", CancellationToken.None);
        await saves.RefreshAsync(user, CancellationToken.None);
        if (!user.IsActive || !HasAddress(user, identity) || user.AwaitsActivation != (hash is not null) || (hash is null && !user.EmailConfirmed))
        {
            return AccountSaves.Refused;
        }

        // One person of a provider per account: a mailbox given to somebody else there brings another identifier.
        var name = provider.LoginProvider;
        var subjects = await db.UserLogins.AsNoTracking().Where(l => l.UserId == id && l.LoginProvider == name).Select(static l => l.ProviderKey).ToListAsync(CancellationToken.None);
        if (subjects.Exists(s => s != identity.Subject))
        {
            return AccountSaves.Refused;
        }

        if (subjects.Count == 0)
        {
            db.UserLogins.Add(new IdentityUserLogin<Guid> { LoginProvider = name, ProviderKey = identity.Subject, ProviderDisplayName = provider.Name, UserId = id });
            audit.AddFor(provider.Kind == IdentityProviderKind.Directory ? AuditActions.LdapLinked : AuditActions.SsoLinked, id, user.FullName, $"Вхід через «{provider.Name}»");
        }

        if (hash is not null)
        {
            await ActivateAsync(user, provider, hash);
        }

        if (subjects.Count == 0 && outbox.IsEnabled)
        {
            outbox.Enqueue(AccountSecurityEmails.SignInLinked(user, provider.Name, emailOptions.Value.SiteUrl));
        }

        if (hash is not null)
        {
            return await userManager.UpdateSecurityStampAsync(user);
        }

        await db.SaveChangesAsync(CancellationToken.None);
        return IdentityResult.Success;
    }

    /// <summary>
    /// Makes the account an activated one, as the password step of the activation does. A reset of the authenticator stays: the
    /// e-mailed code is still asked for before a new one is connected (audit AUTH-02), since the provider's word is no proof of
    /// the mailbox now.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="hash">The hash of the password nobody knows.</param>
    /// <returns>A task.</returns>
    private async Task ActivateAsync(User user, IdentityProvider provider, string hash)
    {
        user.EmailConfirmed = true;
        user.ResetActivationFailures();
        user.PasswordHash = hash;

        // ActivationChallenge.Close as one statement: the codes end, a password step still open is over.
        var now = timeProvider.GetUtcNow();
        var address = AccountActivationService.HashEmail(user.NormalizedEmail ?? userManager.NormalizeEmail(user.Email) ?? string.Empty);
        await db.ActivationChallenges
            .Where(c => c.EmailHash == address)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(static c => c.CodeEndedAt, c => c.CodeEndedAt ?? now)
                    .SetProperty(static c => c.ExpiresAt, c => c.VerifiedAt != null && c.ExpiresAt > now ? now : c.ExpiresAt),
                CancellationToken.None);
        audit.AddFor(AuditActions.AccountActivated, user.Id, user.FullName, $"Через «{provider.Name}»");
    }

    /// <summary>
    /// Whether the provider still is what the person was sent to and still vouches for their domain; it stays so until the
    /// transaction ends (an administrator who changes or deletes it waits, then removes the link too).
    /// </summary>
    /// <param name="provider">The provider as it was read.</param>
    /// <param name="identity">The proved person.</param>
    /// <returns>The result.</returns>
    private async Task<bool> StandsAsync(IdentityProvider provider, SsoIdentity identity)
    {
        var (id, issuer, clientId, domain) = (provider.Id, provider.Issuer, provider.ClientIdentifier, IdentityProviderDomain.Of(identity.Email));

        // Of a SAML provider also what the assertion was checked and read with: a certificate taken away links nobody any more.
        var (certificates, subject, email) = (provider.SamlCertificates ?? string.Empty, provider.SamlSubjectAttribute ?? string.Empty, provider.SamlEmailAttribute ?? string.Empty);
        var found = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM identity_providers AS p
            WHERE p.id = {id} AND p.is_enabled AND p.issuer = {issuer} AND p.client_identifier = {clientId}
              AND coalesce(p.saml_certificates, '') = {certificates} AND coalesce(p.saml_subject_attribute, '') = {subject} AND coalesce(p.saml_email_attribute, '') = {email}
              AND EXISTS (SELECT 1 FROM identity_provider_domains AS d WHERE d.provider_id = p.id AND d.domain = {domain})
            FOR SHARE OF p
            """).ToListAsync(CancellationToken.None);
        return found.Count == 1;
    }

    /// <summary>
    /// Refuses a sign-in to an account and says why in the audit trail alone.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The refusal.</returns>
    private async Task<SsoOutcome> RefuseAsync(User user, IdentityProvider provider, string reason)
    {
        await audit.WriteAsync(AuditActions.SignInFailed, user.Id, user.FullName, $"Вхід через «{provider.Name}»: {reason}", CancellationToken.None);
        return new SsoOutcome(null, SsoRefusal.Failed);
    }
}
