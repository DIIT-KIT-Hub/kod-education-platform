using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Audit;

/// <summary>
/// The audit trail (read-only), newest first.
/// </summary>
public static class ListAuditEntries
{
    /// <summary>
    /// The value of <see cref="Query.Trail"/> that selects the platform's own trail.
    /// </summary>
    public const string PlatformTrail = "platform";

    /// <summary>
    /// Paging and filter parameters of the audit trail.
    /// </summary>
    [RequirePermission(Permissions.Audit.View)]
    public sealed record Query : PageRequest, IQuery<Result<PagedResult<AuditEntryDto>>>
    {
        /// <summary>
        /// Gets the action code prefix filter (e.g. <c>auth.</c>).
        /// </summary>
        public string? Action { get; init; }

        /// <summary>
        /// Gets the start of the period (inclusive).
        /// </summary>
        public DateOnly? From { get; init; }

        /// <summary>
        /// Gets the end of the period (inclusive).
        /// </summary>
        public DateOnly? To { get; init; }

        /// <summary>
        /// Gets the trail: <see cref="PlatformTrail"/> for the platform's own, an organization's code for that
        /// organization's trail with the platform's entries about it, nothing for every trail.
        /// </summary>
        public string? Trail { get; init; }
    }

    /// <summary>
    /// Filters and pages the entries of every trail: the platform's (master database) and each organization's (its
    /// database), merged by time; or of one trail (<see cref="Query.Trail"/>). Only a platform administrator reads every
    /// trail and the platform's own: <c>audit.view</c> is an organization's permission, so anyone else reads the trail of
    /// the organization of the request (where they hold it) with the platform's entries about it.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="across">Reads every organization.</param>
    /// <param name="currentUser">The signed-in user.</param>
    /// <param name="organization">The organization of the request.</param>
    internal sealed class Handler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, OrganizationContext organization)
        : IRequestHandler<Query, Result<PagedResult<AuditEntryDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedResult<AuditEntryDto>>> HandleAsync(Query request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var descending = request.SortBy != "occurred" || request.IsDescending;
            var size = request.CurrentPageSize;
            if (request.TooFarForMerge() is { } tooFar)
            {
                return tooFar;
            }

            var needed = request.CurrentPage * size;
            var trail = string.IsNullOrWhiteSpace(request.Trail) ? null : request.Trail.Trim();
            if (!currentUser.Has(Permissions.Administration.AllOrganizations))
            {
                // An organization's auditor reads its own trail only; another trail is not theirs to know of.
                var own = organization.Require().Code;
                if (trail is not null && !string.Equals(trail, own, StringComparison.OrdinalIgnoreCase))
                {
                    return Error.NotFound(Texts.T("Журнал не знайдено."));
                }

                trail = own;
            }

            var platformOnly = string.Equals(trail, PlatformTrail, StringComparison.OrdinalIgnoreCase);
            var code = trail?.ToUpperInvariant();
            var chosen = trail is null || platformOnly
                ? null
                : await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Code == code, cancellationToken);

            var platform = Filter(db.AuditEntries.AsNoTracking(), request);
            if (trail is not null && !platformOnly)
            {
                platform = chosen is null ? platform.Where(static e => false) : About(platform, chosen);
            }

            var total = await platform.CountAsync(cancellationToken);

            // Each trail gives at most the entries up to the end of the page; the merge takes the page from them.
            var candidates = (await platform.OrderByDirection(static e => e.OccurredAt, descending).ThenById().Take(needed).ToListAsync(cancellationToken))
                .ConvertAll(static e => (Entry: e, Code: (string?)null));
            async Task<(int Count, List<AuditEntry> Top)> ReadAsync(OrganizationDbContext organization)
            {
                var entries = Filter(organization.AuditEntries.AsNoTracking(), request);
                return (await entries.CountAsync(cancellationToken), await entries.OrderByDirection(static e => e.OccurredAt, descending).ThenById().Take(needed).ToListAsync(cancellationToken));
            }

            List<Gathered<(int Count, List<AuditEntry> Top)>> organizations = [];
            if (trail is null)
            {
                organizations = await across.EveryAsync(ReadAsync, cancellationToken);
            }
            else if (chosen is { IsActive: true })
            {
                (int Count, List<AuditEntry> Top) read = default;
                await across.RunInAsync(chosen, async services => read = await ReadAsync(services.GetRequiredService<OrganizationDbContext>()));
                organizations.Add(new Gathered<(int Count, List<AuditEntry> Top)>(chosen, read));
            }

            foreach (var part in organizations)
            {
                total += part.Value.Count;
                candidates.AddRange(part.Value.Top.Select(e => (Entry: e, Code: (string?)part.Organization.Code)));
            }

            var page = (descending ? candidates.OrderByDescending(static e => e.Entry.OccurredAt) : candidates.OrderBy(static e => e.Entry.OccurredAt))
                .ThenBy(static e => e.Entry.Id)
                .Skip((request.CurrentPage - 1) * size)
                .Take(size)
                .ToList();
            var userIds = page.Select(static e => e.Entry.UserId).OfType<Guid>().Distinct().ToList();
            var photos = await db.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .Select(static u => new { u.Id, u.PhotoId })
                .ToDictionaryAsync(static u => u.Id, static u => u.PhotoId, cancellationToken);

            return new PagedResult<AuditEntryDto>(
                page.ConvertAll(p => new AuditEntryDto(
                    p.Entry.Id,
                    p.Entry.OccurredAt,
                    p.Entry.Action,
                    p.Entry.UserId,
                    p.Entry.UserName,
                    p.Entry.EntityType,
                    p.Entry.EntityId,
                    p.Entry.Details,
                    p.Entry.IpAddress,
                    p.Entry.UserId is { } user ? photos.GetValueOrDefault(user) : null,
                    p.Code)),
                request.CurrentPage,
                size,
                total);
        }

        /// <summary>
        /// The entries of the platform's trail about an organization: its suspension, resumption, new passwords and
        /// deletion, and what a platform administrator did there (the double audit marks them with the code).
        /// </summary>
        /// <param name="entries">The platform's trail.</param>
        /// <param name="organization">The organization.</param>
        /// <returns>The entries about it.</returns>
        private static IQueryable<AuditEntry> About(IQueryable<AuditEntry> entries, Organization organization)
        {
            var id = organization.Id.ToString();
            var marker = $"[{organization.Code}]";
            return entries.Where(e => (e.EntityType == nameof(Organization) && e.EntityId == id) || (e.Details != null && e.Details.StartsWith(marker)));
        }

        /// <summary>
        /// Applies the filters of the log to one trail.
        /// </summary>
        /// <param name="entries">The trail.</param>
        /// <param name="request">The filters.</param>
        /// <returns>The filtered trail.</returns>
        private static IQueryable<AuditEntry> Filter(IQueryable<AuditEntry> entries, Query request)
        {
            if (!string.IsNullOrWhiteSpace(request.Action))
            {
                var prefix = request.Action.Trim();
                entries = entries.Where(e => e.Action.StartsWith(prefix));
            }

            // The dates are Kyiv calendar days (as shown in the log), not UTC days.
            if (request.From is { } from)
            {
                var start = KyivTime.StartOfDay(from);
                entries = entries.Where(e => e.OccurredAt >= start);
            }

            if (request.To is { } to)
            {
                var end = KyivTime.StartOfDay(to.AddDays(1));
                entries = entries.Where(e => e.OccurredAt < end);
            }

            if (request.Search is { } search)
            {
                var term = search;
                entries = entries.Where(e =>
                    (e.UserName != null && e.UserName.Contains(term))
                    || (e.Details != null && e.Details.Contains(term))
                    || (e.IpAddress != null && e.IpAddress.Contains(term)));
            }

            return entries;
        }
    }

    /// <summary>
    /// <c>GET /api/v1/audit-entries</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api)
            => api.MapGet("audit-entries", HandleAsync).RequirePermission(Permissions.Audit.View).WithTags("AuditEntries");

        /// <summary>
        /// Lists audit entries, newest first.
        /// </summary>
        /// <param name="query">Paging and filters.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A page of entries.</returns>
        private static async Task<Results<Ok<PagedResult<AuditEntryDto>>, ProblemHttpResult>> HandleAsync(
            [AsParameters] Query query,
            IRequestHandler<Query, Result<PagedResult<AuditEntryDto>>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(query, cancellationToken)).ToOk();
    }
}
