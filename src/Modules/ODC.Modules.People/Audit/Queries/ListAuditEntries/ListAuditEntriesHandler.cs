using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Audit.Dtos;
using ODC.Modules.People.Audit.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// Filters and pages the entries of every trail: the platform's (master database) and each organization's (its
/// database), merged by time, by event or by trail; or of one trail (<see cref="ListAuditEntriesQuery.Trail"/>). Only a platform administrator reads every
/// trail and the platform's own: <c>audit.view</c> is an organization's permission, so anyone else reads the trail of
/// the organization of the request (where they hold it) with the platform's entries about it. A search of 32 hexadecimal
/// digits also finds the entries of that trace (the <c>traceId</c> a person reports from an error). Every read is itself
/// audited (<see cref="AuditActions.AuditViewed"/>, PCI DSS 10.2.1.3): in the platform's trail, and a read of one
/// organization's trail in that organization's trail too, so the organization sees who reads its trail.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="across">Reads every organization.</param>
/// <param name="currentUser">The signed-in user.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="log">Describes the entries of the page and records the read.</param>
internal sealed class ListAuditEntriesHandler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, OrganizationContext organization, AuditLog log)
    : IRequestHandler<ListAuditEntriesQuery, Result<PagedResult<AuditEntryDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<AuditEntryDto>>> HandleAsync(ListAuditEntriesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var size = request.CurrentPageSize;
        var needed = request.CurrentPage * size;
        var trail = string.IsNullOrWhiteSpace(request.Trail) ? null : request.Trail.Trim();
        var platformOnly = false;
        if (currentUser.Has(Permissions.Administration.AllOrganizations))
        {
            // Only here is the word special: an organization registered under it keeps its auditors to its own trail
            // (review TEN-N2).
            platformOnly = string.Equals(trail, AuditLog.PlatformTrail, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // An organization's auditor reads its own trail only; another trail is not theirs to know of.
            var own = organization.Require().Code;
            if (trail is not null && !string.Equals(trail, own, StringComparison.OrdinalIgnoreCase))
            {
                return Error.NotFound(Texts.T("Журнал не знайдено."));
            }

            trail = own;
        }

        var sources = trail is null ? 1 + await db.Organizations.CountAsync(static o => o.State == OrganizationState.Active, cancellationToken) : 2;
        if (request.TooFarForMerge(sources) is { } tooFar)
        {
            return tooFar;
        }

        var code = trail?.ToUpperInvariant();
        var chosen = trail is null || platformOnly
            ? null
            : await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Code == code, cancellationToken);

        var platform = Filter(db.AuditEntries.AsNoTracking(), request);
        if (trail is not null && !platformOnly)
        {
            // The copies of the organization's own entries are left out while its trail is read: they would show twice.
            platform = chosen is null ? platform.Where(static e => false) : AuditLog.About(platform, chosen, copies: !chosen.IsActive);
        }

        // Each trail gives at most the entries up to the end of the page (and one more, which tells whether it goes on), as
        // their identifiers, moments and actions only (review R5-12): the merge takes the page from them, and only the page's
        // entries are read whole (their record of changes is jsonb of up to 64 KB each), never the thousands of
        // candidates of a far page. A trail is counted only when it goes on past them and the client holds no total of
        // these filters yet (the first page always counts): paging on recounts no trail (review R5-12).
        var counting = request.KnownTotal is null || request.CurrentPage == 1;
        var platformRead = await ReadTrailAsync(platform, request, needed, counting, cancellationToken);
        var candidates = platformRead.Top.ConvertAll(static e => (Entry: e, Source: (Organization?)null));
        Task<(List<Candidate> Top, int? Count)> ReadAsync(OrganizationDbContext organization)
            => ReadTrailAsync(Filter(organization.AuditEntries.AsNoTracking(), request), request, needed, counting, cancellationToken);

        List<Gathered<(List<Candidate> Top, int? Count)>> organizations = [];
        if (trail is null)
        {
            organizations = await across.ReadEveryAsync(ReadAsync, cancellationToken);
        }
        else if (chosen is { IsActive: true })
        {
            (List<Candidate> Top, int? Count) read = default;
            await across.RunInAsync(chosen, async services => read = await ReadAsync(services.GetRequiredService<OrganizationDbContext>()));
            organizations.Add(new Gathered<(List<Candidate> Top, int? Count)>(chosen, read));
        }

        // The entries known to exist: every trail's count, or, for one not counted, the entries read of it (one more than
        // the page needs, so a total below them is never shown).
        var known = platformRead.Count ?? platformRead.Top.Count;
        var exact = platformRead.Count is not null;
        foreach (var part in organizations)
        {
            known += part.Value.Count ?? part.Value.Top.Count;
            exact &= part.Value.Count is not null;
            candidates.AddRange(part.Value.Top.Select(e => (e, (Organization?)part.Organization)));
        }

        var total = exact ? known : Math.Max(request.KnownTotal ?? 0, known);

        var chosenPage = Merged(candidates, request)
            .Skip((request.CurrentPage - 1) * size)
            .Take(size)
            .ToList();
        var whole = await ReadWholeAsync(chosenPage, cancellationToken);

        // An entry gone between the two reads (the operator archived it meanwhile, or its organization stopped answering)
        // is left out of the page.
        List<(AuditEntry Entry, Organization? Source)> page = [];
        foreach (var candidate in chosenPage)
        {
            if (whole.TryGetValue((candidate.Source?.Id, candidate.Entry.Id), out var entry))
            {
                page.Add((entry, candidate.Source));
            }
        }

        var shown = await log.DescribeAsync(page, cancellationToken);
        await log.RecordReadAsync(DescribeRead(request, trail), chosen, cancellationToken);

        return new PagedResult<AuditEntryDto>(shown, request.CurrentPage, size, total);
    }

    /// <summary>
    /// Reads a trail for a page: the identifiers, moments and actions of its entries up to the end of the page and one more, and
    /// its count — known without a query when the trail ends within them, counted when it goes on and
    /// <paramref name="counting"/>, else none (the client's total stands; review R5-12).
    /// </summary>
    /// <param name="entries">The filtered trail.</param>
    /// <param name="request">The order of the log.</param>
    /// <param name="needed">The entries up to the end of the page.</param>
    /// <param name="counting">Whether a trail that goes on past them is counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries read and the count (null: not counted).</returns>
    private static async Task<(List<Candidate> Top, int? Count)> ReadTrailAsync(IQueryable<AuditEntry> entries, ListAuditEntriesQuery request, int needed, bool counting, CancellationToken cancellationToken)
    {
        var top = await TopAsync(entries, request, needed + 1, cancellationToken);
        if (top.Count <= needed)
        {
            return (top, top.Count);
        }

        return (top, counting ? await entries.CountAsync(cancellationToken) : null);
    }

    /// <summary>
    /// The first entries of a trail in the order of the log: their identifiers, moments and actions only.
    /// </summary>
    /// <param name="entries">The filtered trail.</param>
    /// <param name="request">The order of the log.</param>
    /// <param name="count">How many.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The candidates.</returns>
    private static async Task<List<Candidate>> TopAsync(IQueryable<AuditEntry> entries, ListAuditEntriesQuery request, int count, CancellationToken cancellationToken)
        => (await InOrder(entries, request).Select(static e => new { e.Id, e.OccurredAt, e.Action }).Take(count).ToListAsync(cancellationToken))
            .ConvertAll(static e => new Candidate(e.Id, e.OccurredAt, e.Action));

    /// <summary>
    /// One trail in the order of the log: by time, by the code of the event — the newest of each first —, else (the order
    /// by trail too: a trail is one place of it) the newest first. <see cref="Merged"/> orders the trails together the same way, so
    /// the first entries of each hold every entry of the page. The codes are compared byte by byte on both sides: their
    /// column has the collation <c>C</c>.
    /// </summary>
    /// <param name="entries">The filtered trail.</param>
    /// <param name="request">The order of the log.</param>
    /// <returns>The ordered trail.</returns>
    private static IOrderedQueryable<AuditEntry> InOrder(IQueryable<AuditEntry> entries, ListAuditEntriesQuery request)
        => (request.SortBy switch
        {
            "occurred" => entries.OrderByDirection(static e => e.OccurredAt, request.IsDescending),
            "event" => entries.OrderByDirection(static e => e.Action, request.IsDescending).ThenByDescending(static e => e.OccurredAt),
            _ => entries.OrderByDescending(static e => e.OccurredAt),
        }).ThenById();

    /// <summary>
    /// The candidates of every trail in the order of the log (<see cref="InOrder"/>); by trail, the platform's own comes
    /// before the organizations', which go by their codes.
    /// </summary>
    /// <param name="candidates">The first entries of each trail with its organization (none: the platform's).</param>
    /// <param name="request">The order of the log.</param>
    /// <returns>The ordered candidates.</returns>
    private static IOrderedEnumerable<(Candidate Entry, Organization? Source)> Merged(List<(Candidate Entry, Organization? Source)> candidates, ListAuditEntriesQuery request)
    {
        var descending = request.IsDescending;
        var ordered = request.SortBy switch
        {
            "occurred" => descending ? candidates.OrderByDescending(static c => c.Entry.OccurredAt) : candidates.OrderBy(static c => c.Entry.OccurredAt),
            "event" => (descending
                ? candidates.OrderByDescending(static c => c.Entry.Action, StringComparer.Ordinal)
                : candidates.OrderBy(static c => c.Entry.Action, StringComparer.Ordinal)).ThenByDescending(static c => c.Entry.OccurredAt),
            "trail" => (descending
                ? candidates.OrderByDescending(static c => c.Source?.Code, StringComparer.Ordinal)
                : candidates.OrderBy(static c => c.Source?.Code, StringComparer.Ordinal)).ThenByDescending(static c => c.Entry.OccurredAt),
            _ => candidates.OrderByDescending(static c => c.Entry.OccurredAt),
        };
        return ordered.ThenBy(static c => c.Entry.Id);
    }

    /// <summary>
    /// Applies the filters of the log to one trail.
    /// </summary>
    /// <param name="entries">The trail.</param>
    /// <param name="request">The filters.</param>
    /// <returns>The filtered trail.</returns>
    private static IQueryable<AuditEntry> Filter(IQueryable<AuditEntry> entries, ListAuditEntriesQuery request)
    {
        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            var prefix = request.Action.Trim();
            entries = entries.Where(e => e.Action.StartsWith(prefix));
        }
        else
        {
            // The reads of the log itself (one per page shown) stay out of the whole log: its own category shows them.
            entries = entries.Where(static e => e.Action != AuditActions.AuditViewed);
        }

        // The dates are Kyiv calendar days (as shown in the log), not UTC days.
        if (request.From is { } from)
        {
            var start = KyivTime.StartOfDay(from);
            entries = entries.Where(e => e.OccurredAt >= start);
        }

        if (request.To is { } to)
        {
            var end = KyivTime.StartOfNextDay(to);
            entries = entries.Where(e => e.OccurredAt < end);
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            var trace = TraceIdOf(search);
            entries = entries.Where(e =>
                (e.UserName != null && EF.Functions.ILike(e.UserName, pattern, SearchPattern.Escape))
                || (e.Details != null && EF.Functions.ILike(e.Details, pattern, SearchPattern.Escape))
                || (e.IpAddress != null && EF.Functions.ILike(e.IpAddress, pattern, SearchPattern.Escape))
                || (trace != null && e.TraceId == trace));
        }

        return entries;
    }

    /// <summary>
    /// The trace identifier a search names: 32 hexadecimal digits (in any case, a W3C <c>traceparent</c> too), else null.
    /// </summary>
    /// <param name="search">The searched text.</param>
    /// <returns>The identifier in lower case, or null.</returns>
    private static string? TraceIdOf(string search)
    {
        var text = search.Trim();
        if (text is { Length: 55 } && text[2] == '-' && text[35] == '-')
        {
            text = text[3..35];
        }

        return text.Length == AuditEntry.TraceIdLength && text.All(char.IsAsciiHexDigit) ? text.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Describes a read of the log for its own audit entry: the trail, the category, the period, whether it searched and
    /// the page — never the searched text (a name, an address).
    /// </summary>
    /// <param name="request">The filters.</param>
    /// <param name="trail">The trail read (null: every trail).</param>
    /// <returns>The details.</returns>
    private static string DescribeRead(ListAuditEntriesQuery request, string? trail)
        => string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"Журнал: {trail ?? "усі"}; категорія: {(string.IsNullOrWhiteSpace(request.Action) ? "усі" : request.Action.Trim())}; період: {request.From:yyyy-MM-dd}…{request.To:yyyy-MM-dd}; пошук: {(request.Search is null ? "ні" : "так")}; сторінка {request.CurrentPage}");

    /// <summary>
    /// Reads the entries of a page whole, from the trail each comes from: the platform's in the master database, an
    /// organization's in its own (one read per trail).
    /// </summary>
    /// <param name="page">The page: each entry's identifier and organization (none: the platform's trail).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries by their organization and identifier.</returns>
    private async Task<Dictionary<(Guid? Organization, Guid Id), AuditEntry>> ReadWholeAsync(List<(Candidate Entry, Organization? Source)> page, CancellationToken cancellationToken)
    {
        Dictionary<(Guid? Organization, Guid Id), AuditEntry> whole = [];
        var platformIds = page.Where(static c => c.Source is null).Select(static c => c.Entry.Id).ToList();
        if (platformIds.Count > 0)
        {
            foreach (var entry in await db.AuditEntries.AsNoTracking().Where(e => platformIds.Contains(e.Id)).ToListAsync(cancellationToken))
            {
                whole[(null, entry.Id)] = entry;
            }
        }

        foreach (var trail in page.Where(static c => c.Source is not null).GroupBy(static c => c.Source!.Id))
        {
            var source = trail.First().Source!;
            var ids = trail.Select(static c => c.Entry.Id).ToList();
            try
            {
                await across.RunInAsync(source, async services =>
                {
                    foreach (var entry in await services.GetRequiredService<OrganizationDbContext>().AuditEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(cancellationToken))
                    {
                        whole[(source.Id, entry.Id)] = entry;
                    }
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An organization that stopped answering since its candidates were read is left out, as the work across
                // organizations leaves out one that fails: its entries are missing from this page.
            }
        }

        return whole;
    }

    /// <summary>
    /// What the merge needs of an entry.
    /// </summary>
    /// <param name="Id">The entry.</param>
    /// <param name="OccurredAt">The moment.</param>
    /// <param name="Action">The code of the event.</param>
    private sealed record Candidate(Guid Id, DateTimeOffset OccurredAt, string Action);
}
