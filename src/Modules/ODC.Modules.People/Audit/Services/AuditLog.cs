using ODC.Modules.People.Audit.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.People.Audit.Services;

/// <summary>
/// What every read of the audit log shares, of a page and of one entry alike: which entries of the platform's trail are
/// about an organization, how an entry is shown, and the audit entry of the read itself.
/// </summary>
/// <param name="across">Writes the entry of a read into the organization's trail.</param>
/// <param name="currentUser">The reader.</param>
/// <param name="people">Describes the people the entries name.</param>
/// <param name="audit">Records the read in the platform's trail.</param>
/// <param name="timeProvider">The clock of the organization's entry of the read.</param>
internal sealed class AuditLog(IAcrossOrganizations across, ICurrentUser currentUser, AuditPeople people, IAuditLogger audit, TimeProvider timeProvider)
{
    /// <summary>
    /// The word that names the platform's own trail where an organization's code names that organization's.
    /// </summary>
    public const string PlatformTrail = "platform";

    /// <summary>
    /// The entries of the platform's trail about an organization: its suspension, resumption, new passwords and
    /// deletion, and, with <paramref name="copies"/>, the copies of what a platform administrator did there (the double
    /// audit marks them with the code in brackets, which no other entry's details begin with: <see cref="AuditEntry.CopyFor"/>).
    /// </summary>
    /// <param name="entries">The platform's trail.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="copies">Whether the copies of its own entries count (its trail cannot be read).</param>
    /// <returns>The entries about it.</returns>
    public static IQueryable<AuditEntry> About(IQueryable<AuditEntry> entries, Organization organization, bool copies)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var id = organization.Id.ToString();
        var marker = $"[{organization.Code}]";
        return copies
            ? entries.Where(e => (e.EntityType == nameof(Organization) && e.EntityId == id) || (e.Details != null && e.Details.StartsWith(marker)))
            : entries.Where(e => e.EntityType == nameof(Organization) && e.EntityId == id);
    }

    /// <summary>
    /// Turns entries read whole into what the log shows: each with its record of changes and the people it names.
    /// </summary>
    /// <param name="entries">Each entry with the organization whose trail holds it (none: the platform's trail).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The shown entries, in the same order.</returns>
    public async Task<IReadOnlyList<AuditEntryDto>> DescribeAsync(IReadOnlyCollection<(AuditEntry Entry, Organization? Source)> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var page = entries.Select(static e => (e.Entry, e.Source, Changes: AuditChange.ReadAll(e.Entry.Changes))).ToList();
        var named = page
            .SelectMany(static p => p.Changes.Select(PersonOf).Append(p.Entry.UserId).OfType<Guid>().Select(user => (user, p.Source)))
            .DistinctBy(static p => (p.user, p.Source?.Id))
            .ToList();
        var described = await people.DescribeAsync(named, cancellationToken);
        AuditPersonDto? Person(Guid? user, Organization? source) => user is { } id ? described.GetValueOrDefault((id, source?.Id)) : null;

        return page.ConvertAll(p => new AuditEntryDto(
            p.Entry.Id,
            p.Entry.OccurredAt,
            p.Entry.Action,
            p.Entry.UserId,
            p.Entry.UserName,
            p.Entry.EntityType,
            p.Entry.EntityId,
            p.Entry.Details,
            p.Entry.IpAddress,
            Person(p.Entry.UserId, p.Source),
            p.Source?.Code,
            [.. p.Changes.Select(c => new AuditChangeDto(c.Entity, c.Key, c.State, c.Before, c.After, c.Changed, Person(PersonOf(c), p.Source)))],
            p.Entry.TraceId,
            p.Entry.UserAgent));
    }

    /// <summary>
    /// Audits a read of the log (PCI DSS 10.2.1.3). A read of one organization's trail goes into that organization's trail
    /// first, written in its database at once (a query saves nothing else, and its chain links the entry like any other),
    /// so the organization's own auditors see who read it — its administrators and a platform administrator alike. Every
    /// read then goes into the platform's trail, which keeps the reads of the whole cabinet in one place. The platform's
    /// entry names the trail in its details and is no copy (its details never begin with the organization's code in
    /// brackets), so the organization's view, which shows the platform's entries about it, never shows the read twice. An
    /// organization whose database cannot be read now (suspended, being deleted) has only the platform's entry.
    /// </summary>
    /// <param name="details">What was read, never the searched text or anything of an entry's content.</param>
    /// <param name="organization">The organization whose trail was read, if one was.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RecordReadAsync(string details, Organization? organization, CancellationToken cancellationToken)
    {
        if (organization is { IsActive: true })
        {
            var entry = new AuditEntry(
                timeProvider.GetUtcNow(),
                AuditActions.AuditViewed,
                currentUser.Id,
                currentUser.DisplayName,
                null,
                currentUser.Id?.ToString(),
                details,
                currentUser.IpAddress,
                OdcTelemetry.CurrentTraceId(),
                currentUser.UserAgent);
            await across.RunInAsync(organization, async services =>
            {
                var trailOfIt = services.GetRequiredService<OrganizationDbContext>();
                trailOfIt.AuditEntries.Add(entry);
                await trailOfIt.SaveChangesAsync(cancellationToken);
            });
        }

        await audit.WriteAsync(AuditActions.AuditViewed, currentUser.Id, currentUser.DisplayName, details, cancellationToken);
    }

    /// <summary>
    /// Whose data a recorded change is: the account or its copy in an organization by its key, anything else by the person
    /// it belongs to (a position, a passkey, a signer of a route).
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>The person, or null.</returns>
    private static Guid? PersonOf(AuditChange change)
    {
        var id = change.Entity is nameof(User) or nameof(Member) ? change.Key : (change.After ?? change.Before)?.GetValueOrDefault("UserId");
        return Guid.TryParse(id, out var person) ? person : null;
    }
}
