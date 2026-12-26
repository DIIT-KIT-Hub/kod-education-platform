using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;

/// <summary>
/// Reads the card for whoever sees the document as it is: a guest, and whoever sees a corrected document only as it was sent,
/// is told there is none. A participant who does not keep
/// the contract reads the terms, but neither the notes nor why it was closed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">What of a document the user reads.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="contracts">The rules of the contracts.</param>
/// <param name="links">The links the user is told of.</param>
/// <param name="protocols">The protocols of disagreements the user sees.</param>
internal sealed class GetContractHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    DocumentVisibility visibility,
    ContractDesk contracts,
    DocumentLinkDesk links,
    ContractProtocols protocols)
    : IRequestHandler<GetContractQuery, Result<ContractDto>>
{
    /// <summary>
    /// The most changed terms one answer holds.
    /// </summary>
    private const int MaxChanges = 500;

    /// <summary>
    /// The most documents of a contract one answer holds.
    /// </summary>
    private const int MaxRelated = 200;

    /// <inheritdoc />
    public async Task<Result<ContractDto>> HandleAsync(GetContractQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (await access.FindAsync(id, cancellationToken) is not { } reading)
        {
            return DocumentService.NotFound();
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.DocumentType).Include(static d => d.SentVersion).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (document is null || visibility.IsGuest || !ContractDesk.HasCard(document) || await visibility.FindShownVersionAsync(document, cancellationToken) is not null)
        {
            return ContractDesk.NoCard();
        }

        var terms = await db.ContractTerms.AsNoTracking()
            .Include(static t => t.Responsible)
            .Include(static t => t.Unit)
            .Include(static t => t.ClosedBy)
            .FirstOrDefaultAsync(t => t.DocumentId == id, cancellationToken);
        var rights = await contracts.GetRightsAsync(document, terms, cancellationToken);
        var isKeeper = reading.IsWhole || rights.CanEdit || (terms?.ResponsibleId is { } responsible && responsible == currentUser.Id);
        return new ContractDto(
            terms is null ? null : Describe(terms, isKeeper),
            terms is null ? null : contracts.StateOf(terms, document.IsCompleted),
            terms?.ChangedAt,
            terms is { Closure: { } closure, ClosedOn: { } day, ClosedAt: { } moment }
                ? new ContractClosingDto(closure, day, isKeeper ? terms.CloseReason : null, terms.ClosedBy?.FullName, moment)
                : null,
            await ReadChangesAsync(id, reading.Since, cancellationToken),
            await ReadRelatedAsync(id, cancellationToken),
            [.. rights.Supplements.Select(static s => new ContractSupplementDto(s.Id, s.RegistrationNumber, s.Title))],
            await ReadDisagreementsAsync(document, terms, isKeeper, cancellationToken),
            rights.CanEdit,
            rights.CanClose);
    }

    /// <summary>
    /// The terms as they are shown.
    /// </summary>
    /// <param name="terms">The card.</param>
    /// <param name="withNotes">Whether the user is told the notes.</param>
    /// <returns>The terms.</returns>
    private static ContractTermsDto Describe(ContractTerms terms, bool withNotes)
        => new(
            terms.Number,
            terms.SignedOn,
            terms.Subject,
            terms.Amount,
            terms.Currency,
            terms.IncludesVat,
            terms.StartsOn,
            terms.EndsOn,
            terms.Prolongation,
            terms.ProlongationMonths,
            terms.NoticeDays,
            terms.NoticeOn,
            terms.Responsible is { } responsible ? new UserRefDto(responsible.Id, responsible.FullName, responsible.PhotoId) : null,
            terms.Unit is { } unit ? new UnitRefDto(unit.Id, unit.Name) : null,
            withNotes ? terms.Notes : null);

    /// <summary>
    /// The identifiers the changes of a term hold.
    /// </summary>
    /// <param name="changes">The changes.</param>
    /// <param name="field">The term.</param>
    /// <returns>The identifiers.</returns>
    private static List<Guid> IdsOf(List<ContractTermChange> changes, ContractField field)
        => changes
            .Where(c => c.Field == field)
            .SelectMany(static c => new[] { c.Before, c.After })
            .Where(static value => value is not null)
            .Select(static value => Guid.Parse(value!))
            .Distinct()
            .ToList();

    /// <summary>
    /// A kept value as it is shown: a person and a unit by their names.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="value">The value.</param>
    /// <param name="names">The names of the people and the units by their identifiers.</param>
    /// <returns>What is shown in its place.</returns>
    private static string? NameOf(ContractTermChange change, string? value, Dictionary<string, string> names)
    {
        var isNamed = change.Field is ContractField.Responsible or ContractField.Unit;
        return isNamed && value is not null ? names.GetValueOrDefault(value) : value;
    }

    /// <summary>
    /// Reads the changes of the terms, those of one moment together.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="since">Since when the user reads about the document; none for everything.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changes, the newest first.</returns>
    private async Task<List<ContractChangeDto>> ReadChangesAsync(Guid id, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var query = db.ContractTermChanges.AsNoTracking().Include(static c => c.User).Where(c => c.DocumentId == id);
        if (since is { } moment)
        {
            query = query.Where(c => c.ChangedAt >= moment);
        }

        var changes = await query.OrderByDescending(static c => c.ChangedAt).ThenBy(static c => c.Id).Take(MaxChanges).ToListAsync(cancellationToken);
        if (changes.Count == 0)
        {
            return [];
        }

        // The people and the units are kept by their identifiers and named as they are called now.
        var people = IdsOf(changes, ContractField.Responsible);
        var units = IdsOf(changes, ContractField.Unit);
        var names = await db.Members.AsNoTracking()
            .Where(m => people.Contains(m.Id))
            .Select(static m => new { m.Id, Name = m.LastName + " " + m.FirstName })
            .ToDictionaryAsync(static m => m.Id.ToString(), static m => m.Name, cancellationToken);
        foreach (var unit in await db.OrganizationUnits.AsNoTracking().Where(u => units.Contains(u.Id)).Select(static u => new { u.Id, u.Name }).ToListAsync(cancellationToken))
        {
            names[unit.Id.ToString()] = unit.Name;
        }

        var bases = changes.Select(static c => c.BasisId).OfType<Guid>().Distinct().ToList();
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => bases.Contains(d.Id)), cancellationToken);
        var agreements = await visible.Select(static d => new ContractSupplementDto(d.Id, d.RegistrationNumber, d.Title)).ToDictionaryAsync(static d => d.Id, cancellationToken);

        return
        [
            .. changes
                .GroupBy(static c => (c.ChangedAt, c.UserId, c.BasisId))
                .Select(g => new ContractChangeDto(
                    g.Key.ChangedAt,
                    g.First().User?.FullName,
                    g.Key.BasisId is { } basis ? agreements.GetValueOrDefault(basis) : null,
                    [.. g.OrderBy(static c => c.Field).Select(c => new ContractFieldChangeDto(c.Field, NameOf(c, c.Before, names), NameOf(c, c.After, names)))])),
        ];
    }

    /// <summary>
    /// Reads the protocols of disagreements the user sees and works out what they mean for the contract.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="terms">Its card, if it was filled in.</param>
    /// <param name="withNote">Whether the user is told the note.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The disagreements.</returns>
    private async Task<ContractDisagreementsDto> ReadDisagreementsAsync(Document document, ContractTerms? terms, bool withNote, CancellationToken cancellationToken)
    {
        var found = (await protocols.ReadAsync([document.Id], cancellationToken))[document.Id].ToList();
        var (state, since) = ContractDisagreements.Of(found);
        return new ContractDisagreementsDto(
            state,
            since,
            found.ConvertAll(static p => new ContractRelatedDto(p.DocumentId, p.RegistrationNumber, p.Title, p.Kind, p.Status, p.IsCompleted ? p.EndedAt : null)),
            withNote ? terms?.DisagreementNote : null,
            terms is not null && await contracts.CanNoteAsync(document, terms, cancellationToken),
            terms?.Closure is null && currentUser.Has(Permissions.Documents.Create));
    }

    /// <summary>
    /// Reads the supplementary agreements and the acts of the contract the user sees.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents, the newest first.</returns>
    private async Task<List<ContractRelatedDto>> ReadRelatedAsync(Guid id, CancellationToken cancellationToken)
    {
        var shown = await links.GetShownAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        return await shown
            .Where(l => l.ToId == id && (l.Kind == DocumentLinkKind.SupplementTo || l.Kind == DocumentLinkKind.ActTo))
            .Join(visible, static l => l.FromId, static d => d.Id, static (l, d) => new { l.Kind, Document = d })
            .OrderByDescending(static r => r.Document.CreatedAt)
            .Take(MaxRelated)
            .Select(r => new ContractRelatedDto(
                r.Document.Id,
                r.Document.RegistrationNumber,
                withheld.Contains(r.Document.Id) ? r.Document.SentVersion!.Title : r.Document.Title,
                r.Kind,
                r.Document.Status,
                r.Document.CompletedAt))
            .ToListAsync(cancellationToken);
    }
}
