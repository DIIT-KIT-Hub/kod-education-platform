using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// The accounts an import created and has not finished: their positions are written, and their invitations queued, after
/// the transaction that creates them, so a process that dies in between leaves accounts nobody is told of. A mark saved
/// with the account (a row of <c>user_tokens</c>, no secret) says so until the save that queues its invitation takes it
/// away: the import run again finishes exactly those, and invites nobody twice.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="context">The organization of the import.</param>
/// <param name="currentUser">Who imports.</param>
/// <param name="outbox">The e-mail outbox.</param>
/// <param name="emailOptions">The e-mail settings (site address for the links).</param>
internal sealed class UnfinishedAccounts(
    MasterDbContext db,
    OrganizationContext context,
    ICurrentUser currentUser,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions)
{
    /// <summary>
    /// The provider of the mark, apart from those of Identity.
    /// </summary>
    internal const string Provider = "odc-import";

    /// <summary>
    /// The name of the mark.
    /// </summary>
    internal const string Name = "unfinished";

    /// <summary>
    /// Gets whose the marks are: the person's own imports in this organization. Anybody else sees such an account as any other,
    /// so a mark tells nobody that an address is taken.
    /// </summary>
    private string Owner => $"{context.Require().Id:N}:{currentUser.Id:N}";

    /// <summary>
    /// Marks an account being created; the save of the import writes it.
    /// </summary>
    /// <param name="user">The account.</param>
    public void Add(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        db.UserTokens.Add(new IdentityUserToken<Guid> { UserId = user.Id, LoginProvider = Provider, Name = Name, Value = Owner });
    }

    /// <summary>
    /// Finds which accounts an earlier run of this person left unfinished and still await activation.
    /// </summary>
    /// <param name="users">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers.</returns>
    public async Task<HashSet<Guid>> FindAsync(IReadOnlyCollection<User> users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        var ids = users.Where(static u => u.AwaitsActivation).Select(static u => u.Id).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var owner = Owner;
        return await db.UserTokens.AsNoTracking()
            .Where(t => ids.Contains(t.UserId) && t.LoginProvider == Provider && t.Name == Name && t.Value == owner)
            .Select(static t => t.UserId)
            .ToHashSetAsync(cancellationToken);
    }

    /// <summary>
    /// Queues the invitations of the accounts that work (when e-mail is configured) and takes the marks of all away, in one
    /// transaction.
    /// </summary>
    /// <param name="users">The accounts, with their positions written.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task FinishAsync(IReadOnlyCollection<User> users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        if (users.Count == 0)
        {
            return;
        }

        var ids = users.Select(static u => u.Id).ToList();
        var attempt = 0;
        await db.InTransactionAsync(
            async ct =>
            {
                if (attempt++ > 0)
                {
                    outbox.Discard();
                    db.DiscardChanges();
                }

                if (outbox.IsEnabled)
                {
                    foreach (var user in users.Where(static u => u.IsActive))
                    {
                        outbox.Enqueue(AccountEmails.Invitation(user, emailOptions.Value.SiteUrl));
                    }
                }

                await db.SaveChangesAsync(ct);
                return await db.UserTokens.Where(t => ids.Contains(t.UserId) && t.LoginProvider == Provider && t.Name == Name).ExecuteDeleteAsync(ct);
            },
            cancellationToken);

        // The rows are gone from the database: the unit of work must not look for them again.
        foreach (var mark in db.ChangeTracker.Entries<IdentityUserToken<Guid>>().Where(static e => e.Entity.LoginProvider == Provider).ToList())
        {
            mark.State = EntityState.Detached;
        }
    }
}
