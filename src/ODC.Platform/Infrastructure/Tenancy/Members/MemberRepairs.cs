using System.Collections.Concurrent;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// The member copies waiting to be written (in memory, one server): those that failed in an organization (its database
/// was down or behind) and the deferred ones (a change of only the last sign-in, for every organization of the account:
/// <see cref="Everywhere"/>). <see cref="MemberRepairService"/> writes them; a lost entry is repaired by the seeding at the
/// next start.
/// </summary>
public sealed class MemberRepairs
{
    /// <summary>
    /// The key of accounts whose copies are written in every organization they belong to.
    /// </summary>
    public static readonly Guid Everywhere = Guid.Empty;

    /// <summary>
    /// The accounts due per organization.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, byte>> _due = new();

    /// <summary>
    /// Gets a value indicating whether anything is due.
    /// </summary>
    public bool Any => !_due.IsEmpty;

    /// <summary>
    /// Adds accounts whose copies are due in an organization (or <see cref="Everywhere"/>).
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="userIds">The accounts.</param>
    public void Add(Guid organizationId, IEnumerable<Guid> userIds)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var accounts = _due.GetOrAdd(organizationId, static _ => new ConcurrentDictionary<Guid, byte>());
        foreach (var id in userIds)
        {
            accounts[id] = 0;
        }
    }

    /// <summary>
    /// Takes everything due (what fails again is added again).
    /// </summary>
    /// <returns>The accounts per organization.</returns>
    public IReadOnlyList<(Guid OrganizationId, IReadOnlyList<Guid> UserIds)> Take()
    {
        var taken = new List<(Guid, IReadOnlyList<Guid>)>();
        foreach (var organizationId in _due.Keys)
        {
            if (_due.TryRemove(organizationId, out var accounts) && !accounts.IsEmpty)
            {
                taken.Add((organizationId, [.. accounts.Keys]));
            }
        }

        return taken;
    }
}
