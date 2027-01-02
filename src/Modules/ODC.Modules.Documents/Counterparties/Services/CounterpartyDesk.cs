using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// What the slices of the directory of counterparties share: its refusals, its save, its filters, and which counterparties
/// a document may name.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CounterpartyDesk(OrganizationDbContext db, ICurrentUser currentUser, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a code another counterparty has.
    /// </summary>
    public const string CodeTakenErrorCode = "counterparty_code_taken";

    /// <summary>
    /// The error code of a deletion of a counterparty documents name.
    /// </summary>
    public const string InUseErrorCode = "counterparty_in_use";

    /// <summary>
    /// Gets a value indicating whether the current user keeps the directory, and so sees the taxpayer numbers whole.
    /// </summary>
    public bool KeepsDirectory => currentUser.Has(Permissions.Counterparties.Manage);

    /// <summary>
    /// The error of a counterparty that does not exist in this organization's database.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Контрагента не знайдено."));

    /// <summary>
    /// The error of a deletion of a counterparty documents name.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error InUse() => Error.Conflict(Texts.T("Цього контрагента зазначено в документах або угодах, тому його не можна видалити. Зробіть його неактивним, щоб автори його не обирали."), InUseErrorCode);

    /// <summary>
    /// Narrows the directory by its filters. The search reads the names and the public code; a taxpayer number is found by
    /// nobody, since a part of one would tell the rest of it digit by digit.
    /// </summary>
    /// <param name="counterparties">The counterparties.</param>
    /// <param name="search">A part of a name or of the code.</param>
    /// <param name="kind">Who they are.</param>
    /// <param name="isActive">Whether they are offered to authors.</param>
    /// <returns>The narrowed query.</returns>
    public static IQueryable<Counterparty> Filter(IQueryable<Counterparty> counterparties, string? search, CounterpartyKind? kind, bool? isActive)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Containing(search.Trim());
            counterparties = counterparties.Where(c => EF.Functions.ILike(c.SearchText, pattern, SearchPattern.Escape));
        }

        if (kind is { } wanted)
        {
            counterparties = counterparties.Where(c => c.Kind == wanted);
        }

        return isActive is { } active ? counterparties.Where(c => c.IsActive == active) : counterparties;
    }

    /// <summary>
    /// Checks the counterparties an author chose for a document: active ones, or those the document names already.
    /// </summary>
    /// <param name="chosen">The chosen counterparties.</param>
    /// <param name="current">The counterparties of the document, for one that exists.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckForDocumentAsync(IReadOnlyList<Guid> chosen, IReadOnlyList<Guid> current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(current);
        var wanted = chosen.Distinct().ToList();
        if (wanted.Count > DocumentCounterparty.MaxPerDocument)
        {
            return Error.Validation(Texts.T("Документ може мати не більше {0} контрагентів.", DocumentCounterparty.MaxPerDocument));
        }

        if (wanted.Count == 0)
        {
            return null;
        }

        var found = await db.Counterparties.CountAsync(c => wanted.Contains(c.Id) && (c.IsActive || current.Contains(c.Id)), cancellationToken);
        return found == wanted.Count ? null : Error.Validation(Texts.T("Оберіть контрагентів зі списку."));
    }

    /// <summary>
    /// Writes the typed data into a counterparty.
    /// </summary>
    /// <param name="counterparty">The counterparty.</param>
    /// <param name="data">The data.</param>
    public void Apply(Counterparty counterparty, CounterpartyData data)
    {
        ArgumentNullException.ThrowIfNull(counterparty);
        ArgumentNullException.ThrowIfNull(data);
        counterparty.Identify(data.Kind, data.Name, data.ShortName, data.Code);
        counterparty.Describe(data.Address, data.Note);
        Replace(counterparty, data.Contacts);
    }

    /// <summary>
    /// Replaces the contacts of a counterparty. The row of a stored one is written with them, so of two people changing them
    /// at once the second is told, and the moment of the change is kept.
    /// </summary>
    /// <param name="counterparty">The counterparty.</param>
    /// <param name="contacts">The contacts in their order.</param>
    public void Replace(Counterparty counterparty, IReadOnlyList<CounterpartyContactData> contacts)
    {
        ArgumentNullException.ThrowIfNull(counterparty);
        if (counterparty.SetContacts(contacts) && db.Entry(counterparty) is { State: EntityState.Unchanged or EntityState.Modified } entry)
        {
            entry.Property(static c => c.Name).IsModified = true;
        }
    }

    /// <summary>
    /// Saves the change with its audit entry; a code another request took meanwhile is refused like one taken before.
    /// </summary>
    /// <param name="counterparty">The counterparty.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(Counterparty counterparty, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(counterparty);
        var details = counterparty.Edrpou is { } edrpou ? $"«{counterparty.Name}» ({edrpou})" : $"«{counterparty.Name}»";
        audit.Add(auditAction, nameof(Counterparty), counterparty.Id.ToString(), details);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Saves what changed in the directory.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, CounterpartyConfiguration.EdrpouIndex)
            || DatabaseErrors.IsUniqueViolation(exception, CounterpartyConfiguration.TaxNumberIndex))
        {
            return Error.Conflict(Texts.T("Контрагент із таким кодом уже є в довіднику."), CodeTakenErrorCode);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // A document named the counterparty between the check and the deletion.
            return InUse();
        }
    }
}
