using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;

/// <summary>
/// Reads the numbers of a round, and counts who joined its units since.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="recipients">Expands what the round was chosen by.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetAcquaintanceSheetHandler(OrganizationDbContext db, AcquaintanceDesk desk, AcquaintanceRecipients recipients, TimeProvider timeProvider)
    : IRequestHandler<GetAcquaintanceSheetQuery, Result<AcquaintanceSheetDto>>
{
    /// <inheritdoc />
    public async Task<Result<AcquaintanceSheetDto>> HandleAsync(GetAcquaintanceSheetQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (document, round) = found.Value;
        var head = await AcquaintanceRounds.Of(db, document.Id).AsNoTracking().ToListAsync(cancellationToken);
        var units = await db.AcquaintanceEntries.AsNoTracking()
            .Where(e => e.RoundId == round.Id && e.UnitId != null)
            .GroupBy(static e => e.UnitId!.Value)
            .Select(static g => new
            {
                Id = g.Key,
                Name = g.Max(static e => e.UnitName),
                Recipients = g.Count(),
                Acknowledged = g.Count(static e => e.State == AcquaintanceEntryState.Acknowledged),
            })
            .ToListAsync(cancellationToken);

        var joined = 0;
        var isReminded = false;
        if (round.State == AcquaintanceRoundState.Open)
        {
            joined = (await recipients.ExpandAsync(document, AddNewEmployeesHandler.ChoicesOf(round), round.RequiresSignature, round.Id, cancellationToken)).People.Count;
            var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
            isReminded = await db.AcquaintanceNotices.AsNoTracking().AnyAsync(n => n.RoundId == round.Id && n.Day == today, cancellationToken);
        }

        return new AcquaintanceSheetDto(
            document.RegistrationNumber,
            document.Title,
            document.CompletedAt,
            document.File.Sha256,
            head.Find(r => r.Id == round.Id)!,
            round.Sources.Select(static s => s.Name).Order(StringComparer.CurrentCulture).ToList(),
            units.OrderBy(static u => u.Name, StringComparer.CurrentCulture).Select(static u => new AcquaintanceUnitDto(u.Id, u.Name ?? string.Empty, u.Recipients, u.Acknowledged)).ToList(),
            joined,
            isReminded);
    }
}
