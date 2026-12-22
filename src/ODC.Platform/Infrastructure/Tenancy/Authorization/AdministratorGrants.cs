using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// The operator's way back into a cabinet nobody administers any more (<c>grant-administrator EMAIL --yes</c>, audit
/// findings TEN-03 and TEN-04): <see cref="PlatformAdministrators"/> keeps the administration from losing its last
/// administrator, but a cabinet of an earlier version, or one whose only administrator is gone, may have none. An existing
/// account gets the administrator's role at the root unit of an active organization — one the person works in, else the
/// earliest — beside the positions it has, and is unblocked when it was blocked. No password is set or shown: an account
/// that awaits activation is activated by its owner as usual. Audited in the platform's trail and in that of the
/// organization. It runs under the rule's lock, like every change of the administrators.
/// </summary>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="organizations">Runs work in an organization.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
/// <param name="cache">The access cache.</param>
/// <param name="time">The clock.</param>
public sealed class AdministratorGrants(
    IServiceScopeFactory scopes,
    OrganizationScopes organizations,
    OrganizationSchema schema,
    PlatformAdministrators administrators,
    AccessCache cache,
    TimeProvider time)
{
    /// <summary>
    /// The name of the audit entries' author: the operator at the server's console.
    /// </summary>
    internal const string Operator = "grant-administrator";

    /// <summary>
    /// How long the command waits for a change of the administrators under way.
    /// </summary>
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Makes an account an administrator of the platform, or tells what that would change.
    /// </summary>
    /// <param name="email">The address of the account as typed.</param>
    /// <param name="confirmed">Whether to do it (else nothing changes).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was or would be done.</returns>
    public async Task<AdministratorGrant> GrantAsync(string email, bool confirmed, CancellationToken cancellationToken)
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
            return Refuse("No account has this address: only an existing account is made an administrator.");
        }

        var registered = await master.Organizations.AsNoTracking().OrderBy(static o => o.CreatedAt).ThenBy(static o => o.Id).ToListAsync(cancellationToken);
        var ready = registered.Where(schema.IsReady).ToList();
        if (ready.Count == 0)
        {
            return Refuse(DescribeNoneReady(registered));
        }

        var workplaces = await master.Memberships.AsNoTracking().Where(m => m.UserId == user.Id).OrderBy(static m => m.CreatedAt).Select(static m => m.OrganizationId).ToListAsync(cancellationToken);
        var organization = workplaces.Select(id => ready.Find(o => o.Id == id)).FirstOrDefault(static o => o is not null) ?? ready[0];
        var role = await master.Roles.AsNoTracking().Where(static r => r.Code == SystemRoles.Administrator).Select(static r => r.Id).SingleAsync(cancellationToken);
        var placed = await organizations.RunAsync(
            organization,
            services => services.GetRequiredService<OrganizationDbContext>().StaffPositions.AnyAsync(p => p.UserId == user.Id && p.RoleId == role, cancellationToken));

        var steps = new List<string>();
        if (!placed)
        {
            steps.Add($"The account gets a position with the administrator's role at the root unit of {organization.Code} (its other positions stay).");
        }

        if (!user.IsActive)
        {
            steps.Add("The account is blocked: it is unblocked.");
        }

        if (confirmed && steps.Count > 0)
        {
            await SaveAsync(scope.ServiceProvider, user, placed ? null : (organization, role), cancellationToken);
        }

        return new AdministratorGrant(
            null,
            steps,
            user.AwaitsActivation ? "The account has no password: its owner activates it on the sign-in page (Activate) with a code sent to this address, so e-mail must work." : null);
    }

    /// <summary>
    /// A refusal.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The outcome.</returns>
    private static AdministratorGrant Refuse(string reason) => new(reason, [], null);

    /// <summary>
    /// Says what to repair when no organization can take the administrator: a position counts only in an active one.
    /// </summary>
    /// <param name="registered">The registry.</param>
    /// <returns>The reason.</returns>
    private static string DescribeNoneReady(List<Organization> registered)
    {
        var active = registered.Where(static o => o.IsActive).Select(static o => o.Code).ToList();
        if (active.Count > 0)
        {
            return $"No active organization has the schema of this version ({string.Join(", ", active)}): run migrate first.";
        }

        var suspended = registered.Where(static o => o.State == OrganizationState.Suspended).Select(static o => o.Code).ToList();
        return suspended.Count > 0
            ? $"No organization is active, and a position counts only in an active one. Resume one of these first: {string.Join(", ", suspended)}."
            : "The cabinet has no organization: start it once, the start creates the first one.";
    }

    /// <summary>
    /// Saves the position (the organization's database first, as an edit of the card does), the membership and the account
    /// with the platform's audit entry. A command cut off in between is run again: what is there already is left alone.
    /// </summary>
    /// <param name="services">The services of the master's scope.</param>
    /// <param name="user">The account (tracked).</param>
    /// <param name="position">The organization and the role of the new position, or <see langword="null"/> when the account
    /// has it already.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SaveAsync(IServiceProvider services, User user, (Organization Organization, Guid Role)? position, CancellationToken cancellationToken)
    {
        var master = services.GetRequiredService<MasterDbContext>();
        if (position is var (organization, role))
        {
            var entry = EntryOf(user, $"Оператор сервера надав {user.Email} роль адміністратора");
            await organizations.RunAsync(organization, async own =>
            {
                var target = own.GetRequiredService<OrganizationDbContext>();
                var member = await SeedMembers.GetTrackedAsync(target, user, cancellationToken);
                var kept = member.Positions.Select(static p => (p.OrganizationUnitId, p.RoleId, p.Title, p.IsPrimary)).ToList();

                // The root unit of an organization has its identifier.
                member.SetPositions([.. kept, (organization.Id, role, "Системний адміністратор", !kept.Exists(static p => p.IsPrimary))]);
                target.AuditEntries.Add(entry);
                await target.SaveChangesAsync(cancellationToken);
            });
            await services.GetRequiredService<Memberships>().SyncAsync(organization.Id, [(user.Id, true)], cancellationToken);
            master.AuditEntries.Add(entry.CopyFor(organization.Code));
        }

        if (!user.IsActive)
        {
            user.SetActive(true);

            // A running server that read the account before must lose its save, not block it again.
            user.ConcurrencyStamp = Guid.NewGuid().ToString();
            master.AuditEntries.Add(EntryOf(user, $"Оператор сервера розблокував {user.Email}, щоб платформу було кому адмініструвати"));
        }

        await master.SaveChangesAsync(cancellationToken);
        cache.Changed();
    }

    /// <summary>
    /// An audit entry of the grant.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="details">The details.</param>
    /// <returns>The entry.</returns>
    private AuditEntry EntryOf(User user, string details)
        => new(time.GetUtcNow(), AuditActions.AdministratorGranted, null, Operator, nameof(User), user.Id.ToString(), details, null);
}
