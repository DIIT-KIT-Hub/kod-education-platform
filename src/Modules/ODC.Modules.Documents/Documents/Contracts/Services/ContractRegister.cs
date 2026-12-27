using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// Filters and sorts the register of contracts for the list, its totals and its export alike (scoped). Its rows are the
/// contracts among the documents <see cref="DocumentVisibility"/> shows, amounts included: there is no other permission. A
/// contract its author is correcting is left out for whoever sees it only as it was sent, since its terms may be new.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the hierarchy of the units).</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="documents">The register of documents (the names of counterparties).</param>
/// <param name="contracts">The state of a contract.</param>
/// <param name="protocols">The protocols of disagreements the user sees.</param>
/// <param name="options">How early the end counts as close.</param>
internal sealed class ContractRegister(
    OrganizationDbContext db,
    Catalog catalog,
    DocumentVisibility visibility,
    DocumentRegister documents,
    ContractDesk contracts,
    ContractProtocols protocols,
    IOptions<ContractOptions> options)
{
    /// <summary>
    /// Sorts contracts: those that have no end, no amount, no date, no counterparty or nobody responsible come last whatever
    /// the direction. A contract with several counterparties goes by the first of their names.
    /// </summary>
    /// <param name="cards">The cards.</param>
    /// <param name="request">The sort key and the direction (without a key the earliest end comes first).</param>
    /// <returns>The sorted query.</returns>
    public IOrderedQueryable<ContractTerms> Sort(IQueryable<ContractTerms> cards, ListContractsQuery request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parties = db.DocumentCounterparties;
        var sorted = request.SortBy switch
        {
            "contract" => cards.OrderByDirection(static t => t.Subject, request.IsDescending),
            "counterparties" => request.IsDescending
                ? cards.OrderBy(t => !parties.Any(c => c.DocumentId == t.DocumentId)).ThenByDescending(t => parties.Where(c => c.DocumentId == t.DocumentId).Min(static c => c.Counterparty!.Name))
                : cards.OrderBy(t => !parties.Any(c => c.DocumentId == t.DocumentId)).ThenBy(t => parties.Where(c => c.DocumentId == t.DocumentId).Min(static c => c.Counterparty!.Name)),
            "responsible" => request.IsDescending
                ? cards.OrderBy(static t => t.ResponsibleId == null).ThenByDescending(static t => t.Responsible!.LastName).ThenByDescending(static t => t.Responsible!.FirstName)
                : cards.OrderBy(static t => t.ResponsibleId == null).ThenBy(static t => t.Responsible!.LastName).ThenBy(static t => t.Responsible!.FirstName),
            "state" => ContractStates.InOrder(cards, contracts.Today, options.Value.SoonDays, request.IsDescending),
            "amount" => request.IsDescending
                ? cards.OrderBy(static t => t.Amount == null).ThenByDescending(static t => t.Amount)
                : cards.OrderBy(static t => t.Amount == null).ThenBy(static t => t.Amount),
            "date" => request.IsDescending
                ? cards.OrderBy(static t => t.SignedOn == null).ThenByDescending(static t => t.SignedOn)
                : cards.OrderBy(static t => t.SignedOn == null).ThenBy(static t => t.SignedOn),
            _ => request.IsDescending
                ? cards.OrderBy(static t => t.EndsOn == null).ThenByDescending(static t => t.EndsOn)
                : cards.OrderBy(static t => t.EndsOn == null).ThenBy(static t => t.EndsOn),
        };
        return sorted.ThenById();
    }

    /// <summary>
    /// The contracts the user sees.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards; none for a guest.</returns>
    public async Task<IQueryable<ContractTerms>> GetVisibleAsync(CancellationToken cancellationToken)
    {
        var cards = db.ContractTerms.AsNoTracking();
        if (visibility.IsGuest)
        {
            return cards.Where(static _ => false);
        }

        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        return cards.Where(t => visible.Any(d => d.Id == t.DocumentId && d.PackageId == null && d.DocumentType!.IsContract) && !withheld.Contains(t.DocumentId));
    }

    /// <summary>
    /// The contracts of a state among those given.
    /// </summary>
    /// <param name="cards">The cards.</param>
    /// <param name="state">The state.</param>
    /// <returns>The restricted query.</returns>
    public IQueryable<ContractTerms> In(IQueryable<ContractTerms> cards, ContractState state) => ContractStates.In(cards, state, contracts.Today, options.Value.SoonDays);

    /// <summary>
    /// Finds the contracts of a request.
    /// </summary>
    /// <param name="request">The filters (the sorting and the paging are the caller's).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards, or the refusal.</returns>
    public async Task<Result<IQueryable<ContractTerms>>> FindAsync(ListContractsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        var cards = await GetVisibleAsync(cancellationToken);
        if (request.State is { } state)
        {
            cards = In(cards, state);
        }

        if (request.Disagreements is { } disagreements)
        {
            cards = await protocols.FilterAsync(cards, disagreements, cancellationToken);
        }

        if (request.EndsWithin is { } days)
        {
            var today = contracts.Today;
            var last = today.AddDays(Math.Clamp(days, 0, ContractOptions.MaxRemindDays * 10));
            cards = ContractStates.InForce(cards).Where(t => t.EndsOn >= today && t.EndsOn <= last);
        }

        if (request.CounterpartyId is { } counterparty)
        {
            var named = db.DocumentCounterparties.Where(c => c.CounterpartyId == counterparty).Select(static c => c.DocumentId);
            cards = cards.Where(t => named.Contains(t.DocumentId));
        }

        if (request.ResponsibleId is { } responsible)
        {
            cards = cards.Where(t => t.ResponsibleId == responsible);
        }

        if (request.UnitId is { } unit)
        {
            var units = (await UnitHierarchy.LoadAsync(db, catalog, cancellationToken)).WithDescendants([unit]).ToList();
            cards = cards.Where(t => units.Contains(t.UnitId ?? t.Document!.OrganizationUnitId));
        }

        if (request.AmountFrom is { } least)
        {
            cards = cards.Where(t => t.Amount >= least);
        }

        if (request.AmountTo is { } most)
        {
            cards = cards.Where(t => t.Amount <= most);
        }

        if (request.Currency is { } currency)
        {
            cards = cards.Where(t => t.Currency == currency);
        }

        if (request.Search is { } search)
        {
            var pattern = SearchPattern.Containing(search);
            cards = cards.Where(t => EF.Functions.ILike(t.Subject, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(t.Number!, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(t.Document!.RegistrationNumber!, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(t.Document.Title, pattern, SearchPattern.Escape));
        }

        return Result<IQueryable<ContractTerms>>.Success(cards);
    }

    /// <summary>
    /// Reads the rows of cards, their order kept.
    /// </summary>
    /// <param name="cards">The cards of a page or a file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    public async Task<List<ContractListItemDto>> ReadRowsAsync(IQueryable<ContractTerms> cards, CancellationToken cancellationToken)
    {
        var rows = await cards
            .Select(static t => new
            {
                Terms = t,
                t.Document!.RegistrationNumber,
                t.Document.Title,
                t.Document.Status,
                t.Document.ArchivedFrom,
                Unit = t.Unit != null ? t.Unit.Name : t.Document.OrganizationUnit!.Name,
                ResponsibleName = t.Responsible != null ? t.Responsible.LastName + " " + t.Responsible.FirstName : null,
                PhotoId = t.Responsible != null ? t.Responsible.PhotoId : null,
            })
            .ToListAsync(cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var ids = rows.ConvertAll(static r => r.Terms.DocumentId);
        var parties = await documents.GetCounterpartiesAsync(ids, withheld, cancellationToken);
        var linked = await protocols.ReadAsync(ids, cancellationToken);
        return rows.ConvertAll(r => new ContractListItemDto(
            r.Terms.DocumentId,
            r.RegistrationNumber,
            r.Title,
            r.Terms.Number,
            r.Terms.Subject,
            [.. parties[r.Terms.DocumentId]],
            r.Terms.Amount,
            r.Terms.Currency,
            r.Terms.IncludesVat,
            r.Terms.SignedOn,
            r.Terms.StartsOn,
            r.Terms.EndsOn,
            r.Terms.Prolongation,
            r.Terms.NoticeOn,
            contracts.StateOf(r.Terms, IsCompleted(r.Status, r.ArchivedFrom)),
            ContractDisagreements.Of([.. linked[r.Terms.DocumentId]]).State,
            r.Terms.ResponsibleId is { } responsible ? new UserRefDto(responsible, r.ResponsibleName!, r.PhotoId) : null,
            r.Unit));
    }

    /// <summary>
    /// Whether a document is signed or approved, the archived one too.
    /// </summary>
    /// <param name="status">Its status.</param>
    /// <param name="archivedFrom">The status it had before the archive.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsCompleted(DocumentStatus status, DocumentStatus? archivedFrom)
        => (archivedFrom ?? status) is DocumentStatus.Signed or DocumentStatus.Approved;
}
