using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// The rules of the contracts' cards (scoped): which documents have one, who changes and closes it and when, and whom it may
/// name. The author fills it in while the document may be edited; nobody changes it while the document is on its route; after
/// that it is kept by whoever manages the documents of its unit, and a supplementary agreement the parties of the contract
/// completed (<see cref="ContractParties"/>) may be carried over by its author or by the responsible person. A guest has nothing
/// to do with contracts at all.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="desk">The shared document rules (the units one works in).</param>
/// <param name="links">The links of documents the user is told of.</param>
/// <param name="options">How early the end counts as close.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ContractDesk(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    Catalog catalog,
    DocumentVisibility visibility,
    DocumentService desk,
    DocumentLinkDesk links,
    IOptions<ContractOptions> options,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a change made to a card that is no longer the one shown.
    /// </summary>
    public const string ChangedErrorCode = "contract_changed";

    /// <summary>
    /// The error code of a change of a closed contract.
    /// </summary>
    public const string ClosedErrorCode = "contract_closed";

    /// <summary>
    /// Gets the current Kyiv day.
    /// </summary>
    public DateOnly Today => DeadlineRules.DayOf(timeProvider.GetUtcNow());

    /// <summary>
    /// The answer for a document that has no card of a contract, and for whoever is not shown it.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NoCard() => Error.NotFound(Texts.T("У цього документа немає умов договору."));

    /// <summary>
    /// The refusal of a change of a card that changed since it was shown.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Changed() => Error.Conflict(Texts.T("Умови договору щойно змінив інший користувач. Оновіть сторінку й перевірте їх."), ChangedErrorCode);

    /// <summary>
    /// Whether a document has a card of a contract: a main document of a type that is a contract.
    /// </summary>
    /// <param name="document">The document with its type.</param>
    /// <returns>Whether it has.</returns>
    public static bool HasCard(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document is { IsAnnex: false, DocumentType.IsContract: true };
    }

    /// <summary>
    /// Why the current user may not change the card at all.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="terms">Its card, if it was filled in.</param>
    /// <returns>The refusal.</returns>
    public static Error Refuse(Document document, ContractTerms? terms)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (terms?.Closure is not null)
        {
            return Error.Conflict(Texts.T("Договір уже закрито, тому його умови не змінюються."), ClosedErrorCode);
        }

        return document.Status == DocumentStatus.InSigning
            ? Error.Conflict(Texts.T("Поки документ на розгляді, умови договору не змінюються."))
            : Error.Forbidden();
    }

    /// <summary>
    /// The state of a contract today.
    /// </summary>
    /// <param name="terms">The card.</param>
    /// <param name="status">The status of its document, before the archive when it lies there.</param>
    /// <returns>The state.</returns>
    public ContractState StateOf(ContractTerms terms, DocumentStatus status) => ContractStates.Of(terms, status, Today, options.Value.SoonDays);

    /// <summary>
    /// What the current user may do with the card of a document they see.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="terms">Its card, if it was filled in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rights.</returns>
    public async Task<ContractRights> GetRightsAsync(Document document, ContractTerms? terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (visibility.IsGuest || terms?.Closure is not null || currentUser.Id is not { } me)
        {
            return ContractRights.None;
        }

        var mayCreate = currentUser.Has(Permissions.Documents.Create);
        if (document.IsEditable)
        {
            return ContractRights.None with { CanEdit = document.AuthorId == me && mayCreate };
        }

        if (!document.IsCompleted)
        {
            return ContractRights.None;
        }

        var manages = (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken)).Contains(document.OrganizationUnitId);
        if (terms is null)
        {
            return ContractRights.None with { CanEdit = manages };
        }

        var supplements = await FindSupplementsAsync(document.Id, cancellationToken);
        if (manages)
        {
            return new ContractRights(true, true, supplements);
        }

        var own = terms.ResponsibleId == me ? supplements : supplements.FindAll(s => mayCreate && s.AuthorId == me);
        var agreed = await ContractParties.FindAgreedAsync(db, document.Id, own.ConvertAll(static s => s.Id), cancellationToken);
        return ContractRights.None with { Supplements = own.FindAll(s => agreed.Contains(s.Id)) };
    }

    /// <summary>
    /// Whether the current user may write the note on the disagreements of a contract they are shown the card of: the person
    /// responsible for it and whoever manages the documents of its unit, at any moment until it is closed, and the author
    /// until it is completed.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="terms">Its card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> CanNoteAsync(Document document, ContractTerms terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(terms);
        if (visibility.IsGuest || terms.Closure is not null || currentUser.Id is not { } me)
        {
            return false;
        }

        return terms.ResponsibleId == me
            || (document.AuthorId == me && !document.IsCompleted && currentUser.Has(Permissions.Documents.Create))
            || (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken)).Contains(document.OrganizationUnitId);
    }

    /// <summary>
    /// Checks whom and what the new terms name: a responsible person who works here and may open documents, a unit the user
    /// may register documents in. What the card names already stays allowed.
    /// </summary>
    /// <param name="values">The new terms.</param>
    /// <param name="terms">The card, if it was filled in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckNamedAsync(ContractTermValues values, ContractTerms? terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.ResponsibleId is { } responsible && responsible != terms?.ResponsibleId
            && !await (await GetPossibleKeepersAsync(cancellationToken)).AnyAsync(m => m.Id == responsible, cancellationToken))
        {
            return Error.Validation(Texts.T("Відповідальною може бути лише особа, яка працює в організації та має доступ до документів."));
        }

        if (values.UnitId is { } unit && unit != terms?.UnitId && !(await desk.GetAuthorUnitsAsync(cancellationToken)).Any(u => u.Id == unit))
        {
            return Error.Validation(Texts.T("Оберіть підрозділ зі списку."));
        }

        return null;
    }

    /// <summary>
    /// The people who may be responsible for a contract: they work here and may open documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    public async Task<IQueryable<Member>> GetPossibleKeepersAsync(CancellationToken cancellationToken)
        => (await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken)).AsNoTracking().Where(static m => m.Positions.Any());

    /// <summary>
    /// Finds the completed supplementary agreements of a contract the user sees whose terms were not carried over yet.
    /// </summary>
    /// <param name="contractId">The contract's document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agreements, the earliest completed first.</returns>
    private async Task<List<ContractSupplement>> FindSupplementsAsync(Guid contractId, CancellationToken cancellationToken)
    {
        var shown = await links.GetShownAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var changes = db.ContractTermChanges;
        return await visible
            .Where(static d => d.Status == DocumentStatus.Signed
                || d.Status == DocumentStatus.Approved
                || d.ArchivedFrom == DocumentStatus.Signed
                || d.ArchivedFrom == DocumentStatus.Approved)
            .Where(d => shown.Any(l => l.ToId == contractId && l.FromId == d.Id && l.Kind == DocumentLinkKind.SupplementTo)
                && !changes.Any(c => c.DocumentId == contractId && c.BasisId == d.Id))
            .OrderBy(static d => d.CompletedAt)
            .Select(static d => new ContractSupplement(d.Id, d.RegistrationNumber, d.Title, d.AuthorId))
            .ToListAsync(cancellationToken);
    }
}
