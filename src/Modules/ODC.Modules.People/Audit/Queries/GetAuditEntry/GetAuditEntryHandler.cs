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
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Audit.Queries.GetAuditEntry;

/// <summary>
/// Reads one entry from the trail that holds it, by the rules of the log itself: a platform administrator reads the
/// platform's trail and that of every active organization; anyone else the trail of the organization of the request and,
/// of the platform's, only the entries about that organization. Whatever is not the reader's to know of — another
/// trail, any other entry of the platform's — answers as an entry that does not exist; an organization that does not
/// answer is 503. A read is audited like a read of the log (<see cref="AuditLog.RecordReadAsync"/>), naming the trail
/// and the entry's identifier alone.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="across">Reads the organization's trail.</param>
/// <param name="currentUser">The signed-in user.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="log">Describes the entry and records the read.</param>
internal sealed class GetAuditEntryHandler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, OrganizationContext organization, AuditLog log)
    : IRequestHandler<GetAuditEntryQuery, Result<AuditEntryDto>>
{
    /// <inheritdoc />
    public async Task<Result<AuditEntryDto>> HandleAsync(GetAuditEntryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trail = request.Trail.Trim();
        var isPlatform = string.Equals(trail, AuditLog.PlatformTrail, StringComparison.OrdinalIgnoreCase);

        // Whose trail is read or, for an auditor of an organization, whom the platform's entries must be about; none for
        // a platform administrator who reads the platform's trail.
        Organization? concerned = null;
        if (!currentUser.Has(Permissions.Administration.AllOrganizations))
        {
            concerned = await FindOrganizationAsync(organization.Require().Code, cancellationToken);
            if (concerned is null)
            {
                return Error.NotFound();
            }
        }
        else if (!isPlatform)
        {
            concerned = await FindOrganizationAsync(trail, cancellationToken);
        }

        // An organization registered under the special word keeps its auditors to its own trail (review TEN-N2): the word
        // is their code first, and then opens no more of the platform's trail than it does for any other auditor.
        if (concerned is not null && string.Equals(trail, concerned.Code, StringComparison.OrdinalIgnoreCase)
            && await ReadOrganizationAsync(concerned, request.Id, cancellationToken) is { } own)
        {
            return await AnswerAsync(own, concerned, concerned, cancellationToken);
        }

        if (isPlatform)
        {
            var entries = concerned is null ? db.AuditEntries : AuditLog.About(db.AuditEntries, concerned, copies: false);
            if (await FindAsync(entries, request.Id, cancellationToken) is { } entry)
            {
                return await AnswerAsync(entry, null, concerned, cancellationToken);
            }
        }

        return Error.NotFound();
    }

    /// <summary>
    /// Finds an entry in a trail.
    /// </summary>
    /// <param name="entries">The trail, or the part of it the reader may know of.</param>
    /// <param name="id">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or null.</returns>
    private static Task<AuditEntry?> FindAsync(IQueryable<AuditEntry> entries, Guid id, CancellationToken cancellationToken)
        => entries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <summary>
    /// Finds an active organization by its code: the trail of any other one is not read.
    /// </summary>
    /// <param name="code">The code, in any case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organization, or null.</returns>
    private async Task<Organization?> FindOrganizationAsync(string code, CancellationToken cancellationToken)
    {
        var normalized = code.ToUpperInvariant();
        return await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Code == normalized && o.State == OrganizationState.Active, cancellationToken);
    }

    /// <summary>
    /// Finds an entry in an organization's own trail.
    /// </summary>
    /// <param name="source">The organization.</param>
    /// <param name="id">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or null.</returns>
    /// <exception cref="OrganizationUnavailableException">The organization is not ready or does not answer: "not found"
    /// would deny an entry that may well be there.</exception>
    private async Task<AuditEntry?> ReadOrganizationAsync(Organization source, Guid id, CancellationToken cancellationToken)
    {
        var (done, entry) = await across.TryReadAsync(source, trail => FindAsync(trail.AuditEntries, id, cancellationToken), cancellationToken);
        return done ? entry : throw new OrganizationUnavailableException("The organization whose audit trail was asked for did not answer.");
    }

    /// <summary>
    /// Describes the entry found and audits the read.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="source">The organization whose trail holds it (none: the platform's trail).</param>
    /// <param name="concerned">The organization whose trail records the read too, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The shown entry.</returns>
    private async Task<AuditEntryDto> AnswerAsync(AuditEntry entry, Organization? source, Organization? concerned, CancellationToken cancellationToken)
    {
        var shown = await log.DescribeAsync([(entry, source)], cancellationToken);
        await log.RecordReadAsync($"Журнал: {source?.Code ?? AuditLog.PlatformTrail}; запис: {entry.Id}", concerned, cancellationToken);
        return shown[0];
    }
}
