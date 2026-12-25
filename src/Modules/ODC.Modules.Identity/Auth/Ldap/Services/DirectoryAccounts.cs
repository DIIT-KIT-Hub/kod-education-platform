using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Tells whose password is a directory's: that of every account whose address belongs to an enabled directory, but for the
/// accounts a directory never signs in — a platform administrator's (whoever runs a directory must not become the
/// administrator of the cabinet) and one whose address its owner never proved.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="permissions">What an account holds in every organization.</param>
internal sealed class DirectoryAccounts(MasterDbContext db, IAccountPermissions permissions)
{
    /// <summary>
    /// The code of the refusal to change a password that is the directory's.
    /// </summary>
    public const string PasswordCode = "directory_password";

    /// <summary>
    /// The refusal to change a password that is the directory's.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error PasswordIsDirectorys()
        => Error.Validation(Texts.T("Ви входите з паролем каталогу вашої організації, тож змінюють його там, а не в кабінеті."), PasswordCode);

    /// <summary>
    /// Finds the enabled directory of an address's domain. The operator's list of hosts is not asked here: a directory taken
    /// off it stops the sign-in of its people instead of giving them another way in.
    /// </summary>
    /// <param name="email">The address, as it is kept or typed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The directory with its domains, or <see langword="null"/>.</returns>
    public async Task<IdentityProvider?> FindAsync(string? email, CancellationToken cancellationToken)
    {
        if (IdentityProviderDomain.Of(EmailAddress.Normalize(email)) is not { } domain)
        {
            return null;
        }

        return await db.IdentityProviders.AsNoTracking()
            .Include(static p => p.Domains)
            .FirstOrDefaultAsync(p => p.Kind == IdentityProviderKind.Directory && p.IsEnabled && p.Domains.Any(d => d.Domain == domain), cancellationToken);
    }

    /// <summary>
    /// Whether an account of a directory's domain still signs in with the cabinet's password.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="OrganizationUnavailableException">An organization of the account does not answer, so whether it
    /// administers the platform is not known.</exception>
    public async Task<bool> KeepsOwnPasswordAsync(IdentityProvider provider, User user, CancellationToken cancellationToken)
    {
        if ((await permissions.GetCompleteUnionAsync(user.Id, cancellationToken)).Contains(Permissions.Administration.AllOrganizations))
        {
            return true;
        }

        return !user.AwaitsActivation && !user.EmailConfirmed && await FindSubjectAsync(provider, user, cancellationToken) is null;
    }

    /// <summary>
    /// Whether the password of an account is a directory's.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="OrganizationUnavailableException">See <see cref="KeepsOwnPasswordAsync"/>.</exception>
    public async Task<bool> GovernsAsync(User user, CancellationToken cancellationToken)
        => await FindAsync(user.Email, cancellationToken) is { } provider && !await KeepsOwnPasswordAsync(provider, user, cancellationToken);

    /// <summary>
    /// The identifier an account is linked with in a directory.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifier, or <see langword="null"/> before the first sign-in.</returns>
    public async Task<string?> FindSubjectAsync(IdentityProvider provider, User user, CancellationToken cancellationToken)
    {
        var (id, name) = (user.Id, provider.LoginProvider);
        return await db.UserLogins.AsNoTracking().Where(l => l.UserId == id && l.LoginProvider == name).Select(static l => l.ProviderKey).FirstOrDefaultAsync(cancellationToken);
    }
}
