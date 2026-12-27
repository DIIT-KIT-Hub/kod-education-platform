using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Compares a document with the contracts a person linked it to: the acts of a contract together, its invoices apart, since
/// an invoice and an act of the same work are not added up. It counts only the documents the reader sees, and whoever shows
/// the answer always says so: saying it only when one is hidden would tell of the hidden one.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="links">The links the user is told of.</param>
internal sealed class ContractAmountCheck(OrganizationDbContext db, DocumentVisibility visibility, DocumentLinkDesk links)
{
    /// <summary>
    /// How many contracts of one document are looked at.
    /// </summary>
    private const int MaxContracts = 10;

    /// <summary>
    /// How many documents of one contract are added up.
    /// </summary>
    private const int MaxRelated = 1000;

    /// <summary>
    /// Compares a document with its contracts.
    /// </summary>
    /// <param name="document">The document with its type.</param>
    /// <param name="counterparties">The counterparties it names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An answer for each contract the reader sees.</returns>
    public async Task<IReadOnlyList<ContractCheckDto>> CompareAsync(Document document, IReadOnlyList<Guid> counterparties, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(counterparties);
        if (document.DocumentType is not { IsContract: false } type)
        {
            return [];
        }

        var shown = (await links.GetShownAsync(cancellationToken)).Where(static l => l.Kind == DocumentLinkKind.ActTo || l.Kind == DocumentLinkKind.SupplementTo);
        var linked = await shown.Where(l => l.FromId == document.Id).Select(static l => l.ToId).Distinct().OrderBy(static id => id).Take(MaxContracts).ToListAsync(cancellationToken);
        if (linked.Count == 0)
        {
            return [];
        }

        var contracts = await (await visibility.FindAmongAsync(linked, cancellationToken)).AsNoTracking().IgnoreAutoIncludes()
            .Include(static d => d.DocumentType)
            .Include(static d => d.SentVersion)
            .OrderBy(static d => d.Title)
            .ToListAsync(cancellationToken);
        var own = ConfirmedFacts.Of(type.Fields, document.Fields);
        var answers = new List<ContractCheckDto>();
        foreach (var contract in contracts.Where(ContractDesk.HasCard))
        {
            // Whoever sees a corrected contract only as it was sent is not shown its terms: the same answer as for none.
            var version = await visibility.FindShownVersionAsync(contract, cancellationToken);
            var terms = version is null ? await db.ContractTerms.AsNoTracking().FirstOrDefaultAsync(t => t.DocumentId == contract.Id, cancellationToken) : null;
            var others = terms?.Amount is null || own.Amount is null ? [] : await FindOthersAsync(shown, contract.Id, document, cancellationToken);
            var (outcome, total) = Judge(terms?.Amount, terms?.Currency, terms?.IncludesVat ?? false, own, others);
            answers.Add(new ContractCheckDto(
                contract.Id,
                contract.RegistrationNumber,
                version?.Title ?? contract.Title,
                outcome,
                total is null ? null : terms?.Amount,
                total,
                total is null ? null : terms?.Currency,
                version is null ? await ComparePartiesAsync(contract.Id, counterparties, cancellationToken) : ContractPartyOutcome.Unknown));
        }

        return answers;
    }

    /// <summary>
    /// Compares the amounts. Nothing is converted and no difference is let pass: the reader decides what it means.
    /// </summary>
    /// <param name="contract">The amount of the contract.</param>
    /// <param name="currency">Its currency.</param>
    /// <param name="includesTax">Whether it is known to include the tax, as the whole amount of a document does.</param>
    /// <param name="own">The document.</param>
    /// <param name="others">The other documents of its kind.</param>
    /// <returns>The outcome, with the total when it could be compared.</returns>
    internal static (ContractAmountOutcome Outcome, decimal? Total) Judge(decimal? contract, string? currency, bool includesTax, ConfirmedFacts own, IReadOnlyList<ConfirmedFacts> others)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(others);
        if (contract is not { } limit || string.IsNullOrEmpty(currency))
        {
            return (ContractAmountOutcome.TermsUnavailable, null);
        }

        if (own.Amount is null)
        {
            return (ContractAmountOutcome.NoAmount, null);
        }

        var counted = others.Where(static o => o.Amount is not null).Prepend(own).ToList();
        if (counted.Exists(static f => string.IsNullOrEmpty(f.Currency)))
        {
            return (ContractAmountOutcome.CurrencyUnknown, null);
        }

        if (counted.Exists(f => !string.Equals(f.Currency, currency, StringComparison.OrdinalIgnoreCase)))
        {
            return (ContractAmountOutcome.CurrencyDiffers, null);
        }

        var total = counted.Sum(static f => f.Amount ?? 0);
        if (total <= limit)
        {
            return (ContractAmountOutcome.Within, total);
        }

        return (includesTax ? ContractAmountOutcome.Exceeds : ContractAmountOutcome.TaxUnknown, total);
    }

    /// <summary>
    /// The other documents of the same kind linked to a contract, among those the reader sees as they are.
    /// </summary>
    /// <param name="shown">The links the reader is told of.</param>
    /// <param name="contractId">The contract.</param>
    /// <param name="document">The document itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What people entered in them.</returns>
    private async Task<IReadOnlyList<ConfirmedFacts>> FindOthersAsync(IQueryable<DocumentLink> shown, Guid contractId, Document document, CancellationToken cancellationToken)
    {
        var ids = await shown.Where(l => l.ToId == contractId && l.FromId != document.Id).Select(static l => l.FromId).Distinct().OrderBy(static id => id).Take(MaxRelated).ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var documents = await (await visibility.FindAmongAsync(ids, cancellationToken)).AsNoTracking().IgnoreAutoIncludes()
            .Where(d => d.AnnulledAt == null && d.Status != DocumentStatus.Rejected && d.ArchivedFrom != DocumentStatus.Rejected && !withheld.Contains(d.Id))
            .Select(static d => new { d.Fields, d.DocumentType!.Code, d.DocumentType.IsContract, Definitions = d.DocumentType.Fields })
            .ToListAsync(cancellationToken);
        var isInvoice = RequisiteLists.IsInvoice(document.DocumentType!.Code);
        return [.. documents.Where(d => !d.IsContract && RequisiteLists.IsInvoice(d.Code) == isInvoice).Select(static d => ConfirmedFacts.Of(d.Definitions, d.Fields))];
    }

    /// <summary>
    /// Whether a contract names one of the counterparties of a document.
    /// </summary>
    /// <param name="contractId">The contract.</param>
    /// <param name="counterparties">The counterparties of the document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<ContractPartyOutcome> ComparePartiesAsync(Guid contractId, IReadOnlyList<Guid> counterparties, CancellationToken cancellationToken)
    {
        var parties = await db.DocumentCounterparties.AsNoTracking().Where(c => c.DocumentId == contractId).Select(static c => c.CounterpartyId).ToListAsync(cancellationToken);
        if (parties.Count == 0 || counterparties.Count == 0)
        {
            return ContractPartyOutcome.Unknown;
        }

        return parties.Exists(counterparties.Contains) ? ContractPartyOutcome.Named : ContractPartyOutcome.NotNamed;
    }
}
