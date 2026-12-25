using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// Reads the registry and the master database, then (an active organization with the latest schema) its own
/// database inside a scope of that organization.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="schema">The schema the databases must have.</param>
/// <param name="scopes">Runs work inside an organization.</param>
/// <param name="usage">How much the files of an organization take.</param>
/// <param name="sizes">How much the database of an organization takes.</param>
/// <param name="options">The settings of the organizations.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class GetOrganizationHandler(
    MasterDbContext db,
    OrganizationSchema schema,
    OrganizationScopes scopes,
    StorageUsage usage,
    DatabaseSizes sizes,
    IOptions<OrganizationOptions> options,
    TimeProvider timeProvider,
    ILogger<GetOrganizationHandler> logger) : IRequestHandler<GetOrganizationQuery, Result<OrganizationDetailsDto>>
{
    /// <summary>
    /// The most people the answer lists (the users page of the organization has them all).
    /// </summary>
    public const int PeopleLimit = 500;

    /// <summary>
    /// How many entries of the audit trail the answer carries.
    /// </summary>
    private const int EventCount = 12;

    /// <inheritdoc />
    public async Task<Result<OrganizationDetailsDto>> HandleAsync(GetOrganizationQuery request, CancellationToken cancellationToken)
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
        var (fileSize, fileCount) = await usage.OfAsync(organization.Id, cancellationToken);
        var current = schema.IsCurrent(organization);
        var stored = new OrganizationStorageDto(
            organization.DatabaseName,
            await GetDatabaseSizeAsync(organization, cancellationToken),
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
            catch (Exception exception) when (exception is DbException or OrganizationUnavailableException)
            {
                LogUnreadable(logger, organization.Code, exception);
            }
        }

        var people = inside?.People ?? await GetPeopleFromAccountsAsync(memberIds, cancellationToken);
        var events = (inside?.Events ?? [])
            .Concat(await GetPlatformEventsAsync(organization, copies: inside is null, cancellationToken))
            .OrderByDescending(static e => e.OccurredAt)
            .Take(EventCount)
            .ToList();
        return new OrganizationDetailsDto(
            organization.Id,
            organization.Code,
            organization.Name,
            organization.ShortName,
            organization.State,
            organization.CreationStep,
            organization.DeleteAfter,
            options.Value.DeletionGraceDays,
            organization.DeletionError,
            organization.DeletionFailedAt,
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
        var administrators = await (await organization.GetMembersWithAsync(catalog, Permissions.Users.Manage, cancellationToken))
            .AsNoTracking()
            .Where(static m => m.Positions.Any())
            .OrderBy(static m => m.LastName)
            .ThenBy(static m => m.FirstName)
            .Select(static m => new PersonRow(m.Id, m.LastName, m.FirstName, m.MiddleName, m.Email, m.PhotoId, m.IsActive, m.AwaitsActivation, m.LastSignInAt))
            .ToListAsync(cancellationToken);
        var held = await positions.GetPrimaryAsync(rows.Select(static r => r.Id).Concat(administrators.Select(static a => a.Id)).Distinct(), cancellationToken);

        // The modules count what they keep here (documents, chats, signed files).
        var counts = new Dictionary<ContentKind, ContentCountDto>();
        foreach (var source in services.GetServices<IOrganizationContent>())
        {
            foreach (var count in await source.CountAsync(cancellationToken))
            {
                counts[count.Kind] = count;
            }
        }

        var documents = counts.GetValueOrDefault(ContentKind.Documents);
        var content = new OrganizationContentDto(
            await organization.OrganizationUnits.CountAsync(cancellationToken),
            documents?.Count ?? 0,
            documents?.ByState?.ToDictionary(StringComparer.Ordinal) ?? [],
            counts.GetValueOrDefault(ContentKind.Chats)?.Count ?? 0,
            counts.GetValueOrDefault(ContentKind.SignedFiles)?.Count ?? 0,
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
            .Select(e => new OrganizationEventDto(e.Id, e.OccurredAt, e.Action, e.UserName, e.UserId is { } id ? photos.GetValueOrDefault(id) : null, e.Details))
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
    /// what a platform administrator did there (the double audit marks them with the code in brackets; no other entry's
    /// details begin with one). The copies count only while the organization's own trail could not be read: else they
    /// would show twice.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="copies">Whether the copies of its own entries count.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The newest entries.</returns>
    private async Task<List<OrganizationEventDto>> GetPlatformEventsAsync(Organization organization, bool copies, CancellationToken cancellationToken)
    {
        var id = organization.Id.ToString();
        var marker = $"[{organization.Code}]";
        var about = copies
            ? db.AuditEntries.Where(e => (e.EntityType == nameof(Organization) && e.EntityId == id) || (e.Details != null && e.Details.StartsWith(marker)))
            : db.AuditEntries.Where(e => e.EntityType == nameof(Organization) && e.EntityId == id);
        var entries = await about.AsNoTracking()
            .OrderByDescending(static e => e.OccurredAt)
            .Take(EventCount)
            .Select(static e => new { e.Id, e.OccurredAt, e.Action, e.UserId, e.UserName, e.Details })
            .ToListAsync(cancellationToken);
        var actors = entries.Where(static e => e.UserId is not null).Select(static e => e.UserId!.Value).Distinct().ToList();
        var photos = await db.Users.AsNoTracking()
            .Where(u => actors.Contains(u.Id))
            .Select(static u => new { u.Id, u.PhotoId })
            .ToDictionaryAsync(static u => u.Id, static u => u.PhotoId, cancellationToken);
        return [.. entries.Select(e => new OrganizationEventDto(e.Id, e.OccurredAt, e.Action, e.UserName, e.UserId is { } user ? photos.GetValueOrDefault(user) : null, e.Details))];
    }

    /// <summary>
    /// The people of an organization whose database cannot be read, from their accounts (no positions).
    /// </summary>
    /// <param name="userIds">Its members.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people by name.</returns>
    private async Task<List<OrganizationPersonDto>> GetPeopleFromAccountsAsync(List<Guid> userIds, CancellationToken cancellationToken)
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
    /// The size of an organization's database (read in it: the master's application role may not connect there, review
    /// R5-Q05).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its size in bytes, or <see langword="null"/> when it cannot be read.</returns>
    private async Task<long?> GetDatabaseSizeAsync(Organization organization, CancellationToken cancellationToken)
    {
        try
        {
            return await sizes.OfAsync(organization, cancellationToken);
        }
        catch (DbException exception)
        {
            LogUnreadable(logger, organization.DatabaseName, exception);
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
    private sealed record Inside(OrganizationContentDto Content, List<OrganizationPersonDto> Administrators, List<OrganizationPersonDto> People, List<OrganizationEventDto> Events);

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
        public OrganizationPersonDto ToPerson(Dictionary<Guid, HeldPosition>? held)
        {
            var position = held?.GetValueOrDefault(Id);
            return new OrganizationPersonDto(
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
