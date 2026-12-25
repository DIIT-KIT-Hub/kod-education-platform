using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;

/// <summary>
/// Reads a page of the sheet.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
internal sealed class ListAcquaintanceEntriesHandler(OrganizationDbContext db, AcquaintanceDesk desk)
    : IRequestHandler<ListAcquaintanceEntriesQuery, Result<PagedResult<AcquaintanceEntryDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<AcquaintanceEntryDto>>> HandleAsync(ListAcquaintanceEntriesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        return await Select(db, request.RoundId, request.UnitId, request.State).ToPagedResultAsync(
            static rows => rows.Select(static e => new AcquaintanceEntryDto(
                e.Id,
                new UserRefDto(e.MemberId, e.Member!.LastName + " " + e.Member.FirstName + (e.Member.MiddleName != null ? " " + e.Member.MiddleName : string.Empty), e.Member.PhotoId),
                StoredText.Display(e.Position),
                e.UnitName,
                e.State,
                e.AcknowledgedAt,
                e.Signature != null ? e.Signature.CertificateSerialNumber : null,
                e.Signature != null ? e.Signature.CertificateIssuer : null)),
            new PageRequest { Page = request.Page, PageSize = PageRequest.MaxPageSize },
            cancellationToken);
    }

    /// <summary>
    /// The people of a round in the order of the sheet.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="unitId">Only people of this unit.</param>
    /// <param name="state">Only people in this state.</param>
    /// <returns>The query.</returns>
    internal static IQueryable<AcquaintanceEntry> Select(OrganizationDbContext db, Guid roundId, Guid? unitId, AcquaintanceEntryState? state)
    {
        var entries = db.AcquaintanceEntries.Where(e => e.RoundId == roundId);
        if (unitId is { } unit)
        {
            entries = entries.Where(e => e.UnitId == unit);
        }

        if (state is { } wanted)
        {
            entries = entries.Where(e => e.State == wanted);
        }

        return entries
            .OrderBy(static e => e.Member!.LastName)
            .ThenBy(static e => e.Member!.FirstName)
            .ThenBy(static e => e.Id);
    }
}
