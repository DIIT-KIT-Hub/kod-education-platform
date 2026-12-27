using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// Reads the book of a journal, for the page and the export alike. Whoever reads the book sees every index of it, and the
/// rest only of the documents they see; a search never finds a line by what it withholds. A document being corrected shows
/// the title it was sent with to whoever sees it so.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class JournalBook(OrganizationDbContext db, DocumentVisibility visibility)
{
    /// <summary>
    /// Finds the lines of a journal in the order of their indexes.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="filter">The filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines.</returns>
    public async Task<IQueryable<DocumentRegistration>> FindAsync(Guid journalId, JournalBookFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var lines = db.DocumentRegistrations.AsNoTracking().Where(r => r.JournalId == journalId);
        if (filter.From is { } from)
        {
            lines = lines.Where(r => r.RegisteredOn >= from);
        }

        if (filter.To is { } to)
        {
            lines = lines.Where(r => r.RegisteredOn <= to);
        }

        if (!string.IsNullOrWhiteSpace(filter.Correspondent))
        {
            var name = SearchPattern.Containing(filter.Correspondent.Trim());
            lines = lines.Where(r => documents.Any(d => d.Id == r.DocumentId) && EF.Functions.ILike(r.CorrespondentName!, name, SearchPattern.Escape));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = SearchPattern.Containing(filter.Search.Trim());
            lines = lines.Where(r => EF.Functions.ILike(r.Index, term, SearchPattern.Escape)
                || documents.Any(d => d.Id == r.DocumentId
                    && (EF.Functions.ILike(r.Summary!, term, SearchPattern.Escape)
                        || EF.Functions.ILike(r.CorrespondentNumber!, term, SearchPattern.Escape)
                        || EF.Functions.ILike(withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, term, SearchPattern.Escape))));
        }

        return filter.Descending
            ? lines.OrderByDescending(static r => r.Year).ThenByDescending(static r => r.Number)
            : lines.OrderBy(static r => r.Year).ThenBy(static r => r.Number);
    }

    /// <summary>
    /// Sorts found lines by the column of the book a person chose. A line of a document the user does not see has no value in
    /// any column but the index and the day, so it comes last in both directions, among the others like it by its index: the
    /// order tells nothing the line withholds.
    /// </summary>
    /// <param name="lines">The lines in the order of their indexes.</param>
    /// <param name="request">The sorting.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sorted lines, or the same ones when no column was chosen.</returns>
    public async Task<IQueryable<DocumentRegistration>> SortAsync(IQueryable<DocumentRegistration> lines, PageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(request);
        var descending = request.IsDescending;
        if (request.SortBy == "day")
        {
            return InTurn(lines.OrderByDirection(static r => r.RegisteredOn, descending));
        }

        if (request.SortBy is not ("correspondent" or "summary" or "status" or "registrar"))
        {
            return lines;
        }

        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var members = db.Members;
        return InTurn(request.SortBy switch
        {
            "correspondent" => lines.OrderByColumn(r => documents.Any(d => d.Id == r.DocumentId) ? r.CorrespondentName : null, descending),
            "summary" => lines.OrderByColumn(
                r => documents.Where(d => d.Id == r.DocumentId).Select(d => r.Summary ?? (withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title)).FirstOrDefault(),
                descending),

            // The states are stored by their names: they are put in the order a document passes through them, as in the register.
            "status" => lines.OrderByColumn(
                r => documents
                    .Where(d => d.Id == r.DocumentId)
                    .Select(static d => (int?)(d.Status == DocumentStatus.Draft ? 0 : d.Status == DocumentStatus.InSigning ? 1 : d.Status == DocumentStatus.Rejected ? 2 : d.Status == DocumentStatus.Approved ? 3 : d.Status == DocumentStatus.Signed ? 4 : d.Status == DocumentStatus.Annulled ? 5 : 6))
                    .FirstOrDefault(),
                descending),
            _ => lines.OrderByColumn(
                r => documents.Any(d => d.Id == r.DocumentId) ? members.Where(m => m.Id == r.RegisteredById).Select(static m => m.LastName + " " + m.FirstName).FirstOrDefault() : null,
                descending),
        });
    }

    /// <summary>
    /// Reads lines as the user may see them.
    /// </summary>
    /// <param name="lines">The lines in their order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines in the same order.</returns>
    public async Task<List<JournalEntryDto>> ReadAsync(IReadOnlyList<DocumentRegistration> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var ids = lines.Select(static r => r.DocumentId).ToList();
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var visible = await visibility.FindAmongAsync(ids, cancellationToken);
        var documents = await visible
            .Select(d => new { d.Id, Title = withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, d.Status })
            .ToDictionaryAsync(static d => d.Id, cancellationToken);
        var registrars = lines.Select(static r => r.RegisteredById).OfType<Guid>().Distinct().ToList();
        var names = await db.Members.AsNoTracking()
            .Where(m => registrars.Contains(m.Id))
            .Select(static m => new { m.Id, Name = m.LastName + " " + m.FirstName })
            .ToDictionaryAsync(static m => m.Id, static m => m.Name, cancellationToken);
        var acts = db.DestructionActs;
        var destroyed = await db.DestroyedDocuments.AsNoTracking()
            .Where(d => ids.Contains(d.Id))
            .Join(acts, static d => d.ActId, static a => a.Id, static (d, a) => new { d.Id, a.Year, a.Number })
            .ToDictionaryAsync(static d => d.Id, static d => DestructionAct.NameOf(d.Year, d.Number), cancellationToken);
        var entries = lines.Select(r => documents.TryGetValue(r.DocumentId, out var document)
            ? new JournalEntryDto(IdOf(r), r.Index, r.RegisteredOn, IsWithheld: false, r.DocumentId, document.Title, r.Summary, r.CorrespondentName, r.CorrespondentNumber, r.CorrespondentDate, r.Way, document.Status, r.RegisteredById is { } id ? names.GetValueOrDefault(id) : null, DestructionAct: null)
            : new JournalEntryDto(IdOf(r), r.Index, r.RegisteredOn, IsWithheld: true, null, null, null, null, null, null, null, null, null, destroyed.GetValueOrDefault(r.DocumentId)));
        return [.. entries];
    }

    /// <summary>
    /// Keeps lines equal in the chosen column in the order of their indexes, which never repeat within a journal.
    /// </summary>
    /// <param name="lines">The sorted lines.</param>
    /// <returns>The lines in one order from page to page.</returns>
    private static IOrderedQueryable<DocumentRegistration> InTurn(IOrderedQueryable<DocumentRegistration> lines)
        => lines.ThenBy(static r => r.Year).ThenBy(static r => r.Number);

    /// <summary>
    /// Identifies a line within its journal by the year and the number of its counter, which never repeat there. An index may
    /// read the same as another one when its template changes, and the identifier of a withheld document is not told.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The identifier.</returns>
    private static string IdOf(DocumentRegistration line) => string.Create(CultureInfo.InvariantCulture, $"{line.Year}-{line.Number}");
}
