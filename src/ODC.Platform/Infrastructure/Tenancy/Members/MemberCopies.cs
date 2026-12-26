using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Writes the profiles of accounts to the databases of the organizations they work in (their memberships) and take part
/// in as guests (their participations: a signer, a chat member from another organization), one organization at a time.
/// Neither an organization that is behind or fails nor the queue fails the change of the account: the transaction that
/// changed it left a row in <see cref="MemberRepairs"/>, removed only once the copies are written, and the copies an
/// organization did not take get a row of their own.
/// </summary>
/// <param name="scopes">Creates scopes of the master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="organizations">Runs work in an organization.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="repairs">The queue of the copies waiting to be written.</param>
/// <param name="logger">The logger.</param>
public sealed partial class MemberCopies(
    IServiceScopeFactory scopes,
    OrganizationRegistry registry,
    OrganizationScopes organizations,
    OrganizationSchema schema,
    MemberRepairs repairs,
    ILogger<MemberCopies> logger)
{
    /// <summary>
    /// Writes the profiles a request changed to the organizations of their accounts, right after its commit, and removes
    /// their rows from the queue. The change is committed, so a failure here is no failure of it: the rows stay, and the
    /// background work writes the copies.
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    /// <param name="tickets">The rows the change left in the queue.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CopyAsync(IReadOnlyCollection<MemberProfile> profiles, IReadOnlyCollection<MemberRepairTicket> tickets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(tickets);
        try
        {
            await CopyEverywhereAsync(profiles, cancellationToken);
            await repairs.CompleteAsync(tickets, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogLeft(logger, tickets.Count, exception);
        }
    }

    /// <summary>
    /// Writes the copies that are due, with the accounts' current profiles, until none is.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many rows of the queue were taken.</returns>
    public async Task<int> RepairAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        while (true)
        {
            var due = await repairs.ClaimAsync(cancellationToken);
            total += due.Count;
            await RepairAsync(due, cancellationToken);
            if (due.Count < MemberRepairs.BatchSize)
            {
                return total;
            }
        }
    }

    /// <summary>
    /// Logs copies that failed in an organization.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Member copies in organization {Code} failed; they are written again later")]
    private static partial void LogFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs copies a request could not finish.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The rows left in the queue.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The member copies of {Count} changed accounts were not finished; the queue writes them")]
    private static partial void LogLeft(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Writes the copies of claimed rows, one organization after another. What a stop or a failure of the master left
    /// untried is given back at once.
    /// </summary>
    /// <param name="due">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task RepairAsync(IReadOnlyList<MemberRepairTicket> due, CancellationToken cancellationToken)
    {
        var untried = due.ToHashSet();
        try
        {
            foreach (var place in due.GroupBy(static t => t.OrganizationId))
            {
                List<MemberRepairTicket> tickets = [.. place];
                var profiles = await ReadProfilesAsync([.. tickets.Select(static t => t.UserId)], cancellationToken);
                if (place.Key is { } organizationId && !await CopyToAsync(organizationId, profiles, cancellationToken))
                {
                    await repairs.FailAsync(tickets, cancellationToken);
                }
                else
                {
                    if (place.Key is null)
                    {
                        await CopyEverywhereAsync(profiles, cancellationToken);
                    }

                    await repairs.CompleteAsync(tickets, cancellationToken);
                }

                untried.ExceptWith(tickets);
            }
        }
        finally
        {
            await repairs.ReleaseAsync(untried, CancellationToken.None);
        }
    }

    /// <summary>
    /// Reads the current profiles of accounts.
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profiles.</returns>
    private async Task<List<MemberProfile>> ReadProfilesAsync(List<Guid> userIds, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        return [.. (await master.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken)).Select(MemberProfile.Of)];
    }

    /// <summary>
    /// Writes profiles to every organization of their accounts; those an organization did not take go to the queue.
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyEverywhereAsync(IReadOnlyCollection<MemberProfile> profiles, CancellationToken cancellationToken)
    {
        if (profiles.Count == 0)
        {
            return;
        }

        var ids = profiles.Select(static p => p.Id).Distinct().ToList();
        foreach (var group in (await GetOrganizationsOfAsync(ids, cancellationToken)).GroupBy(static m => m.OrganizationId))
        {
            var people = group.Select(static m => m.UserId).ToHashSet();
            if (!await CopyToAsync(group.Key, [.. profiles.Where(p => people.Contains(p.Id))], cancellationToken))
            {
                await repairs.AddAsync(group.Key, people, cancellationToken);
            }
        }
    }

    /// <summary>
    /// The organizations of accounts: memberships and participations.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pairs.</returns>
    private async Task<List<(Guid UserId, Guid OrganizationId)>> GetOrganizationsOfAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var members = await master.Memberships
            .AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Select(static m => new { m.UserId, m.OrganizationId })
            .ToListAsync(cancellationToken);
        var guests = await master.Participations
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.OrganizationId })
            .ToListAsync(cancellationToken);
        return [.. members.Concat(guests).Select(static m => (m.UserId, m.OrganizationId)).Distinct()];
    }

    /// <summary>
    /// Writes profiles to one organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when they are to be written again: the organization is behind or failed.</returns>
    private async Task<bool> CopyToAsync(Guid organizationId, List<MemberProfile> profiles, CancellationToken cancellationToken)
    {
        // A suspended organization's database refuses connections; a resumption copies every profile anew.
        if (profiles.Count == 0 || await registry.FindAsync(organizationId, cancellationToken) is not { IsActive: true } organization)
        {
            return true;
        }

        if (!schema.IsCurrent(organization))
        {
            return false;
        }

        try
        {
            await organizations.RunAsync(organization, services => MemberSync.CopyAsync(services.GetRequiredService<OrganizationDbContext>(), profiles, cancellationToken));
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, organization.Code, exception);
            return false;
        }
    }
}
