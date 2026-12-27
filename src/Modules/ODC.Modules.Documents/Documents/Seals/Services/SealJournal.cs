using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Seals.Dtos;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// The journal of the uses of the seal (scoped): every seal put on a document of the organizations where a position of the
/// reader grants the right to put it or to read the audit log, the annulled ones too — a use is a use. Of a document the
/// reader does not see it tells the number alone.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where their positions grant the rights.</param>
/// <param name="visibility">Which documents they see.</param>
internal sealed class SealJournal(OrganizationDbContext db, ICurrentUser currentUser, IAccessScope accessScope, DocumentVisibility visibility)
{
    /// <summary>
    /// The first day that is looked for: nothing is older.
    /// </summary>
    private static readonly DateOnly EarliestDay = new(2000, 1, 1);

    /// <summary>
    /// The last day that is looked for.
    /// </summary>
    private static readonly DateOnly LatestDay = new(2200, 1, 1);

    /// <summary>
    /// Selects the uses the reader may know of, the newest first.
    /// </summary>
    /// <param name="from">The first Kyiv day, if any.</param>
    /// <param name="to">The last Kyiv day (inclusive), if any.</param>
    /// <param name="userId">Only those of this person, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses.</returns>
    public async Task<IOrderedQueryable<SealUseRow>> SelectAsync(DateOnly? from, DateOnly? to, Guid? userId, CancellationToken cancellationToken)
    {
        var made = db.DocumentSignatures.AsNoTracking().Where(static s => s.Kind == SignatureKind.Seal);
        var annulled = db.AnnulledSignatures.AsNoTracking().Where(static s => s.Kind == SignatureKind.Seal);
        if (await GetUnitsAsync(cancellationToken) is { } units)
        {
            var documents = db.Documents.Where(d => units.Contains(d.OrganizationUnitId)).Select(static d => d.Id);
            made = made.Where(s => documents.Contains(s.DocumentId));
            annulled = annulled.Where(s => documents.Contains(s.DocumentId));
        }

        if (from is { } first && first > EarliestDay)
        {
            var start = KyivTime.StartOfDay(first > LatestDay ? LatestDay : first);
            made = made.Where(s => s.SignedAt >= start);
            annulled = annulled.Where(s => s.SignedAt >= start);
        }

        if (to is { } last && last < LatestDay)
        {
            var end = KyivTime.StartOfDay((last < EarliestDay ? EarliestDay : last).AddDays(1));
            made = made.Where(s => s.SignedAt < end);
            annulled = annulled.Where(s => s.SignedAt < end);
        }

        if (userId is { } person)
        {
            made = made.Where(s => s.UserId == person);
            annulled = annulled.Where(s => s.UserId == person);
        }

        return made
            .Select(static s => new SealUseRow
            {
                Id = s.Id,
                DocumentId = s.DocumentId,
                UserId = s.UserId!.Value,
                SignedAt = s.SignedAt,
                OrganizationCode = s.OrganizationCode,
                OrganizationName = s.OrganizationName,
                CertificateSerialNumber = s.Certificate.SerialNumber,
                CertificateIssuer = s.Certificate.IssuerName,
            })
            .Concat(annulled.Select(static s => new SealUseRow
            {
                Id = s.Id,
                DocumentId = s.DocumentId,
                UserId = s.UserId!.Value,
                SignedAt = s.SignedAt,
                OrganizationCode = s.OrganizationCode,
                OrganizationName = s.OrganizationName,
                CertificateSerialNumber = s.Certificate.SerialNumber,
                CertificateIssuer = s.Certificate.IssuerName,
            }))
            .OrderByDescending(static u => u.SignedAt)
            .ThenBy(static u => u.Id);
    }

    /// <summary>
    /// Sorts selected uses by the column of the journal a person chose. The documents are sorted by their numbers, which the
    /// journal tells of each: an order by the titles would tell of those withheld from the reader.
    /// </summary>
    /// <param name="uses">The uses, the newest first.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The sorted uses, or the same ones when no column was chosen.</returns>
    public IOrderedQueryable<SealUseRow> Sort(IOrderedQueryable<SealUseRow> uses, PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(request);
        var documents = db.Documents;
        var people = db.Members;
        return request.SortBy switch
        {
            "document" => uses.OrderByColumn(u => documents.Where(d => d.Id == u.DocumentId).Select(static d => d.RegistrationNumber).FirstOrDefault(), request.IsDescending).ThenBy(static u => u.Id),
            "used" => uses.OrderByDirection(static u => u.SignedAt, request.IsDescending).ThenBy(static u => u.Id),
            "person" => uses.OrderByColumn(u => people.Where(m => m.Id == u.UserId).Select(static m => m.LastName + " " + m.FirstName).FirstOrDefault(), request.IsDescending).ThenBy(static u => u.Id),
            "organization" => uses.OrderByColumn(static u => u.OrganizationName, request.IsDescending).ThenBy(static u => u.Id),
            "certificate" => uses.OrderByDirection(static u => u.CertificateIssuer + " " + u.CertificateSerialNumber, request.IsDescending).ThenBy(static u => u.Id),
            _ => uses,
        };
    }

    /// <summary>
    /// Completes the uses read from the database: who, on which document, and whether the seal still counts.
    /// </summary>
    /// <param name="rows">The uses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The uses in the same order.</returns>
    public async Task<IReadOnlyList<SealUseDto>> DescribeAsync(IReadOnlyList<SealUseRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(static r => r.Id).ToList();
        var documentIds = rows.Select(static r => r.DocumentId).Distinct().ToList();
        var people = rows.Select(static r => r.UserId).Distinct().ToList();
        var annulled = await db.AnnulledSignatures.AsNoTracking().Where(s => ids.Contains(s.Id)).Select(static s => s.Id).ToHashSetAsync(cancellationToken);
        var numbers = await db.Documents.AsNoTracking()
            .Where(d => documentIds.Contains(d.Id))
            .Select(static d => new { d.Id, d.RegistrationNumber })
            .ToDictionaryAsync(static d => d.Id, static d => d.RegistrationNumber, cancellationToken);
        var names = (await db.Members.AsNoTracking().Where(m => people.Contains(m.Id)).ToListAsync(cancellationToken)).ToDictionary(static m => m.Id, static m => m.FullName);
        var titles = await GetTitlesAsync(documentIds, cancellationToken);
        return
        [
            .. rows.Select(r => new SealUseDto(
                r.Id,
                r.SignedAt,
                r.UserId,
                names.GetValueOrDefault(r.UserId) ?? string.Empty,
                r.OrganizationName ?? string.Empty,
                r.OrganizationCode ?? string.Empty,
                r.CertificateSerialNumber,
                r.CertificateIssuer,
                numbers.GetValueOrDefault(r.DocumentId) ?? string.Empty,
                titles.ContainsKey(r.DocumentId) ? r.DocumentId : null,
                titles.GetValueOrDefault(r.DocumentId),
                annulled.Contains(r.Id))),
        ];
    }

    /// <summary>
    /// The units of the organizations whose uses the reader may know of.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units, or <see langword="null"/> for every one.</returns>
    private async Task<List<Guid>?> GetUnitsAsync(CancellationToken cancellationToken)
    {
        var sealing = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Seal, cancellationToken);
        var auditing = await accessScope.GetAdministrationScopeAsync(Permissions.Audit.View, cancellationToken);
        return sealing.Units is { } own && auditing.Units is { } audited ? [.. own.Union(audited)] : null;
    }

    /// <summary>
    /// The titles of the documents the reader sees, each as they see it: one being corrected by what was sent.
    /// </summary>
    /// <param name="ids">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The titles; none of a document they do not see.</returns>
    private async Task<Dictionary<Guid, string>> GetTitlesAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        if (!currentUser.Has(Permissions.Documents.View))
        {
            return [];
        }

        var visible = await visibility.FindAmongAsync(ids, cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        return await visible
            .Select(d => new { d.Id, Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title })
            .ToDictionaryAsync(static d => d.Id, static d => d.Title, cancellationToken);
    }
}
