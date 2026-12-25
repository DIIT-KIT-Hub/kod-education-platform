using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Counterparties.Services;

/// <summary>
/// What the other features of the module ask of the directory of counterparties: the people a document can be sent to by
/// e-mail. Whoever calls it has checked that the person may read the directory.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class CounterpartyDirectory(OrganizationDbContext db)
{
    /// <summary>
    /// How many contacts are found at once.
    /// </summary>
    public const int MaxContacts = 20;

    /// <summary>
    /// Finds the contacts of the active counterparties that have an e-mail address.
    /// </summary>
    /// <param name="search">A part of the person's name or address, or of a name or the public code of the counterparty.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The contacts, at most <see cref="MaxContacts"/>, by the name of the counterparty.</returns>
    public async Task<IReadOnlyList<CounterpartyContactOptionDto>> FindContactsAsync(string? search, CancellationToken cancellationToken)
    {
        var contacts = db.CounterpartyContacts.AsNoTracking()
            .Where(static c => c.Email != null)
            .Join(
                db.Counterparties.AsNoTracking().Where(static c => c.IsActive),
                static contact => contact.CounterpartyId,
                static counterparty => counterparty.Id,
                static (contact, counterparty) => new { Contact = contact, Counterparty = counterparty });
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = SearchPattern.Containing(search.Trim());
            contacts = contacts.Where(p => EF.Functions.ILike(p.Contact.FullName, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(p.Contact.Email!, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(p.Counterparty.SearchText, pattern, SearchPattern.Escape));
        }

        return await contacts
            .OrderBy(static p => p.Counterparty.Name)
            .ThenBy(static p => p.Contact.CounterpartyId)
            .ThenBy(static p => p.Contact.Order)
            .Take(MaxContacts)
            .Select(static p => new CounterpartyContactOptionDto(p.Contact.Id, p.Contact.CounterpartyId, p.Counterparty.Name, p.Contact.FullName, p.Contact.JobTitle, p.Contact.Email!))
            .ToListAsync(cancellationToken);
    }
}
