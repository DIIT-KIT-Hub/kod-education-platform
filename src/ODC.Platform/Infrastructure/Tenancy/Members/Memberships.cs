using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Which organizations a person works in (the memberships of the master database): read for every request (cached), and
/// brought in line with the positions after they change in an organization.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="cache">The access cache.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class Memberships(MasterDbContext master, AccessCache cache, TimeProvider timeProvider)
{
    /// <summary>
    /// How many times a write that raced another request is tried.
    /// </summary>
    private const int Attempts = 3;

    /// <summary>
    /// The organizations of a person, the earliest membership (the default organization) first.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization identifiers.</returns>
    public Task<List<Guid>> GetMembershipsAsync(Guid userId, CancellationToken cancellationToken)
        => cache.GetAsync($"memberships:{userId}", () => ReadMembershipsAsync(userId, cancellationToken));

    /// <summary>
    /// The organizations of a person as <see cref="GetMembershipsAsync"/> gives them, read from the database, not the
    /// cache: for a request that changes something (review R2-C04).
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization identifiers.</returns>
    public Task<List<Guid>> ReadMembershipsAsync(Guid userId, CancellationToken cancellationToken)
        => master.Memberships
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(static m => m.CreatedAt)
            .Select(static m => m.OrganizationId)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// The organizations a person takes part in as a guest (their participations: a document to sign, a chat).
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization identifiers.</returns>
    public Task<List<Guid>> GetParticipationsAsync(Guid userId, CancellationToken cancellationToken)
        => cache.GetAsync($"participations:{userId}", () => master.Participations
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(static p => p.OrganizationId)
            .ToListAsync(cancellationToken));

    /// <summary>
    /// The organizations of several people in one read (from the database, not the cache): for decisions about many
    /// accounts at once (an import).
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people of each organization (only those with a membership).</returns>
    public async Task<IReadOnlyDictionary<Guid, List<Guid>>> GetMembershipsOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, List<Guid>>();
        }

        var ids = userIds.Distinct().ToList();
        var rows = await master.Memberships.AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Select(static m => new { m.OrganizationId, m.UserId })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(static r => r.OrganizationId).ToDictionary(static g => g.Key, static g => g.Select(static r => r.UserId).ToList());
    }

    /// <summary>
    /// Which of the given people are members of an organization (read from the database, not the cache).
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The members among them.</returns>
    public async Task<IReadOnlyList<Guid>> GetMembersAmongAsync(Guid organizationId, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        return userIds.Count == 0
            ? []
            : await master.Memberships.AsNoTracking()
                .Where(m => m.OrganizationId == organizationId && userIds.Contains(m.UserId))
                .Select(static m => m.UserId)
                .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The organizations whose members let a person in as a guest (a document to sign, a chat): only there does the
    /// person get a guest's powers.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization identifiers.</returns>
    public Task<List<Guid>> GetAdmissionsAsync(Guid userId, CancellationToken cancellationToken)
        => cache.GetAsync($"admissions:{userId}", () => ReadAdmissionsAsync(userId, cancellationToken));

    /// <summary>
    /// The organizations whose members let a person in as a guest, as <see cref="GetAdmissionsAsync"/> gives them, read from
    /// the database, not the cache: for a request that changes something (review R2-C04).
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization identifiers.</returns>
    public Task<List<Guid>> ReadAdmissionsAsync(Guid userId, CancellationToken cancellationToken)
        => master.Participations
            .AsNoTracking()
            .Where(p => p.UserId == userId && p.Admitted)
            .Select(static p => p.OrganizationId)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Records who works in an organization after their positions there changed: a person with a position is a member,
    /// a person without one is not. A concurrent request that wrote the same membership (or removed it) is no failure:
    /// the memberships are read again and the change is tried again.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="people">The people and whether they hold a position there now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people whose membership ended.</returns>
    public async Task<IReadOnlyList<Guid>> SyncAsync(Guid organizationId, IReadOnlyCollection<(Guid UserId, bool HasPositions)> people, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(people);
        if (people.Count == 0)
        {
            return [];
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var left = await TrySyncAsync(organizationId, people, cancellationToken);
                cache.Changed();
                return left;
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsRace(exception))
            {
                Forget<Membership>();
                Forget<Participation>();
            }
        }
    }

    /// <summary>
    /// Brings the memberships of an organization in line with the positions in its database (at every start and resume,
    /// so a lost write or a restored database leaves no one with access they lost or without access they hold). The
    /// people whose membership the positions no longer hold are announced first (<paramref name="announce"/>: their
    /// departure in the organization's database), and only the memberships of those announced end, so a failure in
    /// between leaves a membership the next start ends and announces again, never an ended one nobody announced
    /// (review R5-T03).
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="positioned">The people who hold a position there.</param>
    /// <param name="announce">Announces the departures of the given people and returns those it announced
    /// (<see cref="Departures"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many memberships were added, and the people whose membership ended.</returns>
    public async Task<(int Added, IReadOnlyList<Guid> Left)> ReconcileAsync(
        Guid organizationId,
        IReadOnlyCollection<Guid> positioned,
        Func<IReadOnlyCollection<Guid>, Task<IReadOnlyCollection<Guid>>> announce,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(positioned);
        ArgumentNullException.ThrowIfNull(announce);
        var members = await master.Memberships.AsNoTracking().Where(m => m.OrganizationId == organizationId).Select(static m => m.UserId).ToListAsync(cancellationToken);
        var holding = positioned.ToHashSet();
        var added = holding.Except(members).ToList();
        var removed = members.Where(id => !holding.Contains(id)).ToList();
        if (removed.Count > 0)
        {
            var announced = (await announce(removed)).ToHashSet();
            removed = [.. removed.Where(announced.Contains)];
        }

        if (added.Count == 0 && removed.Count == 0)
        {
            return (0, []);
        }

        var left = await SyncAsync(organizationId, [.. added.Select(static id => (id, true)), .. removed.Select(static id => (id, false))], cancellationToken);
        return (added.Count, left);
    }

    /// <summary>
    /// Records that people take part in an organization as guests let in by its members, or are only known there (a
    /// platform administrator at work, a recipient of its notifications); once, and another request recording the same is
    /// no failure. An admission makes a person known there a guest; the other record never takes an admission away.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="userIds">The people.</param>
    /// <param name="admitted">Whether a member of the organization let them in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ParticipateAsync(Guid organizationId, IReadOnlyCollection<Guid> userIds, bool admitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            var known = await master.Participations.Where(p => p.OrganizationId == organizationId && ids.Contains(p.UserId)).ToListAsync(cancellationToken);
            var unadmitted = admitted ? known.Where(static p => !p.Admitted).ToList() : [];
            if (known.Count == ids.Count && unadmitted.Count == 0)
            {
                return;
            }

            var now = timeProvider.GetUtcNow();
            foreach (var id in ids.Except(known.Select(static p => p.UserId)))
            {
                master.Participations.Add(new Participation(id, organizationId, now, admitted));
            }

            foreach (var participation in unadmitted)
            {
                participation.Admit();
            }

            try
            {
                await master.SaveChangesAsync(cancellationToken);
                cache.Changed();
                return;
            }
            catch (DbUpdateException exception) when (attempt < Attempts && DatabaseErrors.IsUniqueViolation(exception))
            {
                Forget<Participation>();
            }
        }
    }

    /// <summary>
    /// Brings the participations of an organization in line with what its database still holds of the people (at every
    /// start): a participation nothing is left of goes (a guest taken off every route and out of every chat, whose
    /// notifications are gone), and an admission whose grounds are gone is withdrawn while something of the person is still
    /// kept there. A person admitted again while this ran (another server serving requests) is
    /// admitted again at once: the evidence of the removed people is read once more after the save.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="evidence">Reads, in the organization, which of the people are still found there and whether they were
    /// let in (<see cref="IParticipationEvidence"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of participations removed and of admissions taken away.</returns>
    public async Task<(int Removed, int Demoted)> SettleParticipationsAsync(
        Guid organizationId,
        Func<IReadOnlyCollection<Guid>, Task<IReadOnlyDictionary<Guid, bool>>> evidence,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var participations = await master.Participations.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
        if (participations.Count == 0)
        {
            return (0, 0);
        }

        var found = await evidence([.. participations.Select(static p => p.UserId)]);
        var removed = participations.Where(p => !found.ContainsKey(p.UserId)).ToList();
        var demoted = participations.Where(p => p.Admitted && found.TryGetValue(p.UserId, out var admitted) && !admitted).ToList();
        if (removed.Count == 0 && demoted.Count == 0)
        {
            return (0, 0);
        }

        master.Participations.RemoveRange(removed);
        foreach (var participation in demoted)
        {
            participation.Withdraw();
        }

        await master.SaveChangesAsync(cancellationToken);
        cache.Changed();

        var again = await evidence([.. removed.Concat(demoted).Select(static p => p.UserId)]);
        var admittedAgain = again.Where(static e => e.Value).Select(static e => e.Key).ToList();
        var knownAgain = again.Where(e => !e.Value && removed.Any(p => p.UserId == e.Key)).Select(static e => e.Key).ToList();
        await ParticipateAsync(organizationId, admittedAgain, admitted: true, cancellationToken);
        await ParticipateAsync(organizationId, knownAgain, admitted: false, cancellationToken);
        return (removed.Count, demoted.Count);
    }

    /// <summary>
    /// One attempt of <see cref="SyncAsync"/>.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="people">The people and whether they hold a position there now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people whose membership ended.</returns>
    private async Task<List<Guid>> TrySyncAsync(Guid organizationId, IReadOnlyCollection<(Guid UserId, bool HasPositions)> people, CancellationToken cancellationToken)
    {
        var ids = people.Select(static p => p.UserId).Distinct().ToList();
        var existing = await master.Memberships
            .Where(m => m.OrganizationId == organizationId && ids.Contains(m.UserId))
            .ToDictionaryAsync(static m => m.UserId, cancellationToken);
        var known = await master.Users.Where(u => ids.Contains(u.Id)).Select(static u => u.Id).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var left = new List<Guid>();
        foreach (var (userId, hasPositions) in people)
        {
            if (hasPositions && !existing.ContainsKey(userId) && known.Contains(userId))
            {
                var membership = new Membership(userId, organizationId, now);
                master.Memberships.Add(membership);
                existing[userId] = membership;
            }
            else if (!hasPositions && existing.Remove(userId, out var ended))
            {
                master.Memberships.Remove(ended);
                left.Add(userId);
            }
        }

        // Whatever admitted a person who leaves (a route, a chat — also as a guest before they were hired) gives them
        // nothing any more, in the same save: only what a member lets them into afterwards admits them again (review
        // R2-T01).
        if (left.Count > 0)
        {
            foreach (var participation in await master.Participations.Where(p => p.OrganizationId == organizationId && p.Admitted && left.Contains(p.UserId)).ToListAsync(cancellationToken))
            {
                participation.Withdraw();
            }
        }

        await master.SaveChangesAsync(cancellationToken);
        return left;
    }

    /// <summary>
    /// Drops the tracked rows of a kind after a failed save, so the next attempt reads them again.
    /// </summary>
    /// <typeparam name="T">The kind of rows.</typeparam>
    private void Forget<T>()
        where T : class
    {
        foreach (var entry in master.ChangeTracker.Entries<T>().ToList())
        {
            entry.State = EntityState.Detached;
        }
    }
}
