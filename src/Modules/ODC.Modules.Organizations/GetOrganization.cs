using System.Data.Common;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Organizations.Contracts;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations;

/// <summary>
/// One organization in detail for the platform administrator: the registry, the size of its database and files, what
/// its database holds, who administers it, its people and its latest events.
/// </summary>
public static partial class GetOrganization
{
    /// <summary>
    /// The most people the answer lists (the users page of the organization has them all).
    /// </summary>
    public const int PeopleLimit = 500;

    /// <summary>
    /// How many entries of the audit trail the answer carries.
    /// </summary>
    private const int EventCount = 12;

    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Code">The code of the organization (its page is addressed by it, like the organization itself).</param>
    [RequirePermission(Permissions.Administration.AllOrganizations)]
    public sealed record Query(string Code) : IQuery<Result<OrganizationDetails>>;

    /// <summary>
    /// Reads the registry and the master database, then (an active organization with the latest schema) its own
    /// database inside a scope of that organization.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="schema">The schema the databases must have.</param>
    /// <param name="scopes">Runs work inside an organization.</param>
    /// <param name="usage">How much the files of an organization take.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="logger">The logger.</param>
    internal sealed partial class Handler(
        MasterDbContext db,
        OrganizationSchema schema,
        OrganizationScopes scopes,
        StorageUsage usage,
        TimeProvider timeProvider,
        ILogger<Handler> logger) : IRequestHandler<Query, Result<OrganizationDetails>>
    {
        /// <inheritdoc />
        public async Task<Result<OrganizationDetails>> HandleAsync(Query request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var code = request.Code.Trim().ToUpperInvariant();
            var organization = await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Code == code, cancellationToken);
            if (organization is null)
            {
                return Error.NotFound(Texts.T("Організацію не знайдено."));
            }

            var memberIds = await db.Memberships.AsNoTracking().Where(m => m.OrganizationId == organization.Id).Select(static m => m.UserId).ToListAsync(cancellationToken);
            var guests = await db.Participations.AsNoTracking().CountAsync(p => p.OrganizationId == organization.Id, cancellationToken);
            var (fileSize, fileCount) = usage.Of(organization.Id);
            var current = schema.IsCurrent(organization);
            var stored = new OrganizationStorage(
                organization.DatabaseName,
                await DatabaseSizeAsync(organization.DatabaseName, cancellationToken),
                organization.SchemaVersion,
                current,
                organization.MigratedAt,
                organization.OwnerPassword is not null,
                fileSize,
                fileCount);

            Inside? inside = null;
            if (organization.State == OrganizationState.Active && current)
            {
                try
                {
                    var since = timeProvider.GetUtcNow().AddDays(-30);
                    inside = await scopes.RunAsync(organization, services => ReadAsync(services, since, cancellationToken));
                }
                catch (DbException exception)
                {
                    LogUnreadable(logger, organization.Code, exception);
                }
            }

            var people = inside?.People ?? await PeopleFromAccountsAsync(memberIds, cancellationToken);
            var events = (inside?.Events ?? [])
                .Concat(await PlatformEventsAsync(organization, cancellationToken))
                .OrderByDescending(static e => e.OccurredAt)
                .Take(EventCount)
                .ToList();
            return new OrganizationDetails(
                organization.Id,
                organization.Code,
                organization.Name,
                organization.ShortName,
                organization.State,
                organization.CreatedAt,
                organization.UpdatedAt,
                stored,
                memberIds.Count,
                guests,
                inside?.Content,
                inside?.Administrators ?? [],
                people,
                events);
        }

        /// <summary>
        /// Reads what an organization's database holds (inside a scope of that organization).
        /// </summary>
        /// <param name="services">The services of the scope.</param>
        /// <param name="since">The start of the last 30 days.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The counts, the administrators, the people and the latest events.</returns>
        private static async Task<Inside> ReadAsync(IServiceProvider services, DateTimeOffset since, CancellationToken cancellationToken)
        {
            var organization = services.GetRequiredService<OrganizationDbContext>();
            var catalog = services.GetRequiredService<Catalog>();
            var positions = services.GetRequiredService<PositionDirectory>();

            // Members with a position work there; the copies of guests have none.
            var staff = organization.Members.AsNoTracking().Where(static m => m.Positions.Any());
            var rows = await staff
                .OrderBy(static m => m.LastName)
                .ThenBy(static m => m.FirstName)
                .Take(PeopleLimit)
                .Select(static m => new PersonRow(m.Id, m.LastName, m.FirstName, m.MiddleName, m.Email, m.PhotoId, m.IsActive, m.AwaitsActivation, m.LastSignInAt))
                .ToListAsync(cancellationToken);
            var administrators = await (await organization.MembersWithAsync(catalog, Permissions.Users.Manage, cancellationToken))
                .AsNoTracking()
                .Where(static m => m.Positions.Any())
                .OrderBy(static m => m.LastName)
                .ThenBy(static m => m.FirstName)
                .Select(static m => new PersonRow(m.Id, m.LastName, m.FirstName, m.MiddleName, m.Email, m.PhotoId, m.IsActive, m.AwaitsActivation, m.LastSignInAt))
                .ToListAsync(cancellationToken);
            var held = await positions.PrimaryAsync(rows.Select(static r => r.Id).Concat(administrators.Select(static a => a.Id)).Distinct(), cancellationToken);

            // The modules count what they keep here (documents, news, chats).
            var counts = new Dictionary<string, ContentCount>(StringComparer.Ordinal);
            foreach (var source in services.GetServices<IOrganizationContent>())
            {
                foreach (var count in await source.CountAsync(cancellationToken))
                {
                    counts[count.Kind] = count;
                }
            }

            var documents = counts.GetValueOrDefault(ContentKinds.Documents);
            var content = new OrganizationContent(
                await organization.OrganizationUnits.CountAsync(cancellationToken),
                documents?.Count ?? 0,
                documents?.ByState?.ToDictionary(StringComparer.Ordinal) ?? [],
                counts.GetValueOrDefault(ContentKinds.News)?.Count ?? 0,
                counts.GetValueOrDefault(ContentKinds.Chats)?.Count ?? 0,
                await staff.CountAsync(m => m.LastSignInAt >= since, cancellationToken),
                await staff.CountAsync(static m => m.AwaitsActivation, cancellationToken),
                await staff.CountAsync(static m => !m.IsActive, cancellationToken),
                await organization.AuditEntries.MaxAsync(static e => (DateTimeOffset?)e.OccurredAt, cancellationToken));

            var entries = await organization.AuditEntries.AsNoTracking()
                .OrderByDescending(static e => e.OccurredAt)
                .Take(EventCount)
                .Select(static e => new { e.Id, e.OccurredAt, e.Action, e.UserId, e.UserName, e.Details })
                .ToListAsync(cancellationToken);
            var actors = entries.Where(static e => e.UserId is not null).Select(static e => e.UserId!.Value).Distinct().ToList();
            var photos = await organization.Members.AsNoTracking()
                .Where(m => actors.Contains(m.Id))
                .Select(static m => new { m.Id, m.PhotoId })
                .ToDictionaryAsync(static m => m.Id, static m => m.PhotoId, cancellationToken);
            var events = entries
                .Select(e => new OrganizationEvent(e.Id, e.OccurredAt, e.Action, e.UserName, e.UserId is { } id ? photos.GetValueOrDefault(id) : null, e.Details))
                .ToList();

            return new Inside(content, [.. administrators.Select(a => a.ToPerson(held))], [.. rows.Select(r => r.ToPerson(held))], events);
        }

        /// <summary>
        /// Logs a database that could not be read for the details of its organization.
        /// </summary>
        /// <param name="logger">The logger.</param>
        /// <param name="name">The organization's code or its database.</param>
        /// <param name="exception">The failure.</param>
        [LoggerMessage(Level = LogLevel.Warning, Message = "The details of organization {Name} could not be read from its database")]
        private static partial void LogUnreadable(ILogger logger, string name, Exception exception);

        /// <summary>
        /// The entries of the platform's trail about an organization: its suspension, resumption and new passwords, and
        /// what a platform administrator did there (the double audit marks them with the code in brackets).
        /// </summary>
        /// <param name="organization">The organization.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The newest entries.</returns>
        private async Task<List<OrganizationEvent>> PlatformEventsAsync(Organization organization, CancellationToken cancellationToken)
        {
            var id = organization.Id.ToString();
            var marker = $"[{organization.Code}]";
            var entries = await db.AuditEntries.AsNoTracking()
                .Where(e => (e.EntityType == nameof(Organization) && e.EntityId == id) || (e.Details != null && e.Details.StartsWith(marker)))
                .OrderByDescending(static e => e.OccurredAt)
                .Take(EventCount)
                .Select(static e => new { e.Id, e.OccurredAt, e.Action, e.UserId, e.UserName, e.Details })
                .ToListAsync(cancellationToken);
            var actors = entries.Where(static e => e.UserId is not null).Select(static e => e.UserId!.Value).Distinct().ToList();
            var photos = await db.Users.AsNoTracking()
                .Where(u => actors.Contains(u.Id))
                .Select(static u => new { u.Id, u.PhotoId })
                .ToDictionaryAsync(static u => u.Id, static u => u.PhotoId, cancellationToken);
            return [.. entries.Select(e => new OrganizationEvent(e.Id, e.OccurredAt, e.Action, e.UserName, e.UserId is { } user ? photos.GetValueOrDefault(user) : null, e.Details))];
        }

        /// <summary>
        /// The people of an organization whose database cannot be read, from their accounts (no positions).
        /// </summary>
        /// <param name="userIds">Its members.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The people by name.</returns>
        private async Task<List<OrganizationPerson>> PeopleFromAccountsAsync(List<Guid> userIds, CancellationToken cancellationToken)
        {
            var rows = await db.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .OrderBy(static u => u.LastName)
                .ThenBy(static u => u.FirstName)
                .Take(PeopleLimit)
                .Select(static u => new PersonRow(u.Id, u.LastName, u.FirstName, u.MiddleName, u.Email!, u.PhotoId, u.IsActive, u.PasswordHash == null, u.LastSignInAt))
                .ToListAsync(cancellationToken);
            return [.. rows.Select(static r => r.ToPerson(null))];
        }

        /// <summary>
        /// The size of a database (PostgreSQL only).
        /// </summary>
        /// <param name="name">The database.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>Its size in bytes, or <see langword="null"/> when it cannot be read.</returns>
        private async Task<long?> DatabaseSizeAsync(string name, CancellationToken cancellationToken)
        {
            if (!db.Database.IsRelational())
            {
                return null;
            }

            try
            {
                var sizes = await db.Database
                    .SqlQuery<long>($"SELECT pg_database_size(datname) AS \"Value\" FROM pg_database WHERE datname = {name}")
                    .ToListAsync(cancellationToken);
                return sizes.Count == 0 ? null : sizes[0];
            }
            catch (DbException exception)
            {
                LogUnreadable(logger, name, exception);
                return null;
            }
        }

        /// <summary>
        /// What the organization's own database gave.
        /// </summary>
        /// <param name="Content">The counts.</param>
        /// <param name="Administrators">The administrators.</param>
        /// <param name="People">The people.</param>
        /// <param name="Events">The latest events.</param>
        private sealed record Inside(OrganizationContent Content, List<OrganizationPerson> Administrators, List<OrganizationPerson> People, List<OrganizationEvent> Events);

        /// <summary>
        /// A person as read from a database.
        /// </summary>
        /// <param name="Id">The account.</param>
        /// <param name="LastName">The last name.</param>
        /// <param name="FirstName">The first name.</param>
        /// <param name="MiddleName">The middle name.</param>
        /// <param name="Email">The e-mail address.</param>
        /// <param name="PhotoId">The profile photo.</param>
        /// <param name="IsActive">Whether the account is active.</param>
        /// <param name="AwaitsActivation">Whether the account waits for activation.</param>
        /// <param name="LastSignInAt">The last sign-in.</param>
        private sealed record PersonRow(Guid Id, string LastName, string FirstName, string? MiddleName, string Email, Guid? PhotoId, bool IsActive, bool AwaitsActivation, DateTimeOffset? LastSignInAt)
        {
            /// <summary>
            /// Adds the primary position.
            /// </summary>
            /// <param name="held">The primary positions (null: unknown).</param>
            /// <returns>The person.</returns>
            public OrganizationPerson ToPerson(Dictionary<Guid, HeldPosition>? held)
            {
                var position = held?.GetValueOrDefault(Id);
                return new OrganizationPerson(
                    Id,
                    PersonName.Full(LastName, FirstName, MiddleName),
                    Email,
                    PhotoId,
                    position is null ? null : position.Title ?? position.RoleName,
                    position?.UnitName,
                    IsActive,
                    AwaitsActivation,
                    LastSignInAt);
            }
        }
    }

    /// <summary>
    /// <c>GET /api/v1/organizations/{code}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapOrganizations().MapGet("{code}", HandleAsync);

        /// <summary>
        /// Shows one organization in detail.
        /// </summary>
        /// <param name="code">The code of the organization.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The organization in detail.</returns>
        private static async Task<Results<Ok<OrganizationDetails>, ProblemHttpResult>> HandleAsync(
            string code,
            IRequestHandler<Query, Result<OrganizationDetails>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Query(code), cancellationToken)).ToOk();
    }
}
