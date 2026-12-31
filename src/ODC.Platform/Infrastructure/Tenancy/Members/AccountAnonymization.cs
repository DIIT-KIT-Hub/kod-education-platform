using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Media;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// The operator's erasure of the personal data of somebody who left for good (<c>anonymize-account EMAIL --yes</c>, audit
/// finding DB-13): the account and its copies in every organization lose the name, the address, the phone, the photo and
/// the taxpayer number, and everything that signs in with it. The account itself stays, since documents, routes and
/// messages point at it.
/// </summary>
/// <remarks>
/// What proves something stays as it is: the signed documents with their signatures and certificates, the evidence of the
/// taxpayer numbers and the audit trails, which are only added to (docs/ORGANIZATION-DATABASES.md says why). The entries
/// of the erasure name the account by its identifier alone. The organizations are written first and the account last, so a
/// command cut off in between still finds the account by its address and is run again; what a person becomes depends on
/// the account's identifier only, so running it again changes nothing more.
/// </remarks>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="organizations">Runs work in an organization.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="admin">Opens a suspended organization's database as its owner.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
/// <param name="images">The files of the photos.</param>
/// <param name="cache">The access cache.</param>
/// <param name="ledger">The record of the erasures outside the master.</param>
/// <param name="time">The clock.</param>
public sealed class AccountAnonymization(
    IServiceScopeFactory scopes,
    OrganizationScopes organizations,
    OrganizationRegistry registry,
    OrganizationDatabaseAdmin admin,
    PlatformAdministrators administrators,
    IMediaStorage images,
    AccessCache cache,
    ErasureLedger ledger,
    TimeProvider time)
{
    /// <summary>
    /// The name of the audit entries' author: the operator at the server's console.
    /// </summary>
    internal const string Operator = "anonymize-account";

    /// <summary>
    /// The author of the entries of an erasure made again in a master restored from a backup (review R5-D07): the
    /// restore, as in its other entries (<see cref="PlatformRestoreCompletion"/>), not the command that erased the
    /// account the first time, which nobody ran now.
    /// </summary>
    internal const string Restore = "restore";

    /// <summary>
    /// How long the command waits for a change of the administrators under way.
    /// </summary>
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Erases the personal data of an account, or tells what that would change.
    /// </summary>
    /// <param name="email">The address of the account as typed.</param>
    /// <param name="confirmed">Whether to do it (else nothing changes).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was or would be done.</returns>
    /// <exception cref="OrganizationUnavailableException">An organization did not answer: whether the person works there is
    /// not known, and their copy there would keep the data.</exception>
    public async Task<AccountAnonymized> AnonymizeAsync(string email, bool confirmed, CancellationToken cancellationToken)
    {
        await using var hold = await administrators.HoldAsync(Wait, cancellationToken);
        if (hold is null)
        {
            return Refuse("Another change of the administrators' rights is being saved: run the command again.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var normalized = EmailAddress.Normalize(email)?.ToUpperInvariant();
        if (normalized is null || await master.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken) is not { } user)
        {
            return Refuse("No account has this address.");
        }

        if (user.IsActive)
        {
            return Refuse("The account is active: block it first (its card in the administration), so nobody loses an account in use by a mistyped address.");
        }

        if ((await hold.CheckAsync(new AdministratorsChange { Barred = new HashSet<Guid> { user.Id } }, cancellationToken)).Error is not null)
        {
            return Refuse("This is the last account that can administer the platform.");
        }

        var across = scope.ServiceProvider.GetRequiredService<IAcrossOrganizations>();
        var found = await across.ReadEveryEvenSuspendedAsync(
            async db => (Positions: await db.StaffPositions.AnyAsync(p => p.UserId == user.Id, cancellationToken), Copy: await db.Members.AnyAsync(m => m.Id == user.Id, cancellationToken)),
            cancellationToken);
        var workplaces = found.Where(static o => o.Value.Positions).Select(static o => o.Organization.Code).ToList();
        if (workplaces.Count > 0)
        {
            return Refuse($"The person still holds a position in {string.Join(", ", workplaces)}: take the positions away first.");
        }

        // One of these is read by nobody, and the copy in it would come back with a cancelled deletion.
        var unsettled = (await registry.GetAllAsync(cancellationToken)).Where(static o => o.State is OrganizationState.Creating or OrganizationState.Deleting).Select(static o => o.Code).ToList();
        if (unsettled.Count > 0)
        {
            return Refuse($"{string.Join(", ", unsettled)} is being created or deleted, and a copy of the profile may be there: wait until that is finished, or cancel the deletion.");
        }

        var copies = found.Where(static o => o.Value.Copy).Select(static o => o.Organization).ToList();
        var steps = new List<string>
        {
            "The name, the address, the phone, the photo and the taxpayer number of the account are replaced or removed; the password, the authenticator, the passkeys and the sessions are deleted.",
            copies.Count > 0 ? $"The copies of the profile follow in {string.Join(", ", copies.Select(static o => o.Code))}." : "No organization has a copy of the profile.",
            "Signed documents, signatures with their certificates, the evidence of taxpayer numbers and the audit trails stay as they are.",
        };
        if (confirmed)
        {
            await SaveAsync(scope.ServiceProvider, user, copies, cancellationToken);
            try
            {
                await ledger.RecordAsync([user.Id], cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"The account was erased, but not recorded in {ledger.File}: a backup of the platform made before would bring its data back unnoticed. Repair the access to the folder; the next start or backup of the platform records it. {exception.Message}", exception);
            }
        }

        return new AccountAnonymized(null, steps);
    }

    /// <summary>
    /// Erases accounts again in a master restored from a backup of before their erasure (review R5-C03). Nothing is asked: the
    /// erasure was decided and done once. The copies in the organizations were erased then; a database restored from a
    /// backup is erased by its own restore (<see cref="ErasedAccounts"/>). The entry of each names the restore as its
    /// author and says that the erasure was made again (review R5-D07).
    /// </summary>
    /// <param name="accounts">The erased accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many held data again.</returns>
    internal async Task<int> EraseAgainAsync(IReadOnlyCollection<Guid> accounts, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var users = (await master.Users.Where(u => accounts.Contains(u.Id)).ToListAsync(cancellationToken)).FindAll(static u => !u.IsAnonymized);
        foreach (var user in users)
        {
            var photo = user.PhotoId;
            user.Anonymize();
            user.SetActive(false);
            await SaveAccountAsync(scope.ServiceProvider, user, photo, again: true, cancellationToken);
        }

        return users.Count;
    }

    /// <summary>
    /// A refusal.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The outcome.</returns>
    private static AccountAnonymized Refuse(string reason) => new(reason, []);

    /// <summary>
    /// Writes the empty profile over the copy in an organization's database and erases what the modules keep there about the
    /// person (<see cref="IMemberTraces"/>).
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="profile">The empty profile.</param>
    /// <param name="traces">What the modules keep there about people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task (nothing is saved yet).</returns>
    private static async Task CopyAsync(OrganizationDbContext db, MemberProfile profile, IReadOnlyList<IMemberTraces> traces, CancellationToken cancellationToken)
    {
        (await db.Members.FirstAsync(m => m.Id == profile.Id, cancellationToken)).Copy(profile);
        foreach (var module in traces)
        {
            await module.ForgetAsync(db, [profile.Id], cancellationToken);
        }
    }

    /// <summary>
    /// Saves the erasure: the copies first, then the account with everything that signs in with it, and last the file of
    /// the photo.
    /// </summary>
    /// <param name="services">The scope of the master database.</param>
    /// <param name="user">The account (tracked).</param>
    /// <param name="copies">The organizations that have a copy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SaveAsync(IServiceProvider services, User user, List<Organization> copies, CancellationToken cancellationToken)
    {
        var photo = user.PhotoId;
        user.Anonymize();
        var profile = MemberProfile.Of(user);
        var traces = services.GetServices<IMemberTraces>().ToList();
        foreach (var organization in copies)
        {
            if (organization.IsActive)
            {
                await organizations.RunAsync(organization, async there =>
                {
                    var db = there.GetRequiredService<OrganizationDbContext>();
                    await CopyAsync(db, profile, traces, cancellationToken);
                    db.AuditEntries.Add(EntryOf(user));
                    await db.SaveChangesAsync(cancellationToken);

                    // Once more: an export that read the former name was saved between the removal above and this save
                    // (review R5-F06).
                    await PreparedFiles.ExpireAllAsync(db, cancellationToken);
                });
            }
            else
            {
                // Its application role may not sign in. Nor is an entry written there: this context links none into the
                // chain of the trail. The platform's entry is the record.
                await using var db = admin.OwnerContext(organization);
                await CopyAsync(db, profile, traces, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await PreparedFiles.ExpireAllAsync(db, cancellationToken);
            }
        }

        await SaveAccountAsync(services, user, photo, again: false, cancellationToken);
    }

    /// <summary>
    /// Saves the erased account with the removal of everything that signs in with it and of what the modules keep about it
    /// (<see cref="IAccountTraces"/>), and deletes the file of the photo.
    /// </summary>
    /// <param name="services">The scope of the master database.</param>
    /// <param name="user">The account (tracked, erased already).</param>
    /// <param name="photo">The photo it had.</param>
    /// <param name="again">Whether a restore erases it again (else the operator's command erases it).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SaveAccountAsync(IServiceProvider services, User user, Guid? photo, bool again, CancellationToken cancellationToken)
    {
        var master = services.GetRequiredService<MasterDbContext>();
        foreach (var module in services.GetServices<IAccountTraces>())
        {
            await module.ForgetAsync(user.Id, cancellationToken);
        }

        master.UserTokens.RemoveRange(await master.UserTokens.Where(t => t.UserId == user.Id).ToListAsync(cancellationToken));
        master.UserLogins.RemoveRange(await master.UserLogins.Where(l => l.UserId == user.Id).ToListAsync(cancellationToken));
        master.Passkeys.RemoveRange(await master.Passkeys.Where(p => p.UserId == user.Id).ToListAsync(cancellationToken));
        if (photo is { } id && await master.MediaFiles.FirstOrDefaultAsync(f => f.Id == id, cancellationToken) is { } file)
        {
            master.MediaFiles.Remove(file);
        }

        master.AuditEntries.Add(again ? AgainEntryOf(user) : EntryOf(user));
        await master.SaveChangesAsync(cancellationToken);

        // The new security stamp has ended them already; the rows name the browsers of the person.
        await master.RefreshTokenFamilies.Where(f => f.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        if (photo is { } removed)
        {
            await images.DeleteAsync(removed, cancellationToken);
        }

        cache.Changed();
    }

    /// <summary>
    /// The audit entry of the erasure: it repeats nothing of what was erased.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The entry.</returns>
    private AuditEntry EntryOf(User user)
        => new(time.GetUtcNow(), AuditActions.AccountAnonymized, null, Operator, nameof(User), user.Id.ToString(), $"Оператор сервера знеособив обліковий запис {user.Id}", null);

    /// <summary>
    /// The audit entry of an erasure made again by a restore (review R5-D07): its author is the restore, and it says why
    /// the account is erased a second time.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The entry.</returns>
    private AuditEntry AgainEntryOf(User user)
        => new(time.GetUtcNow(), AuditActions.AccountAnonymized, null, Restore, nameof(User), user.Id.ToString(), $"Обліковий запис {user.Id} знеособлено повторно: головну базу відновлено з резервної копії, зробленої до його знеособлення", null);
}
