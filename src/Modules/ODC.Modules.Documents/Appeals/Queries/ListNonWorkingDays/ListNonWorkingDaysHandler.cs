using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.ListNonWorkingDays;

/// <summary>
/// Reads the calendar.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListNonWorkingDaysHandler(OrganizationDbContext db) : IRequestHandler<ListNonWorkingDaysQuery, Result<IReadOnlyList<NonWorkingDayDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<NonWorkingDayDto>>> HandleAsync(ListNonWorkingDaysQuery request, CancellationToken cancellationToken)
        => Result<IReadOnlyList<NonWorkingDayDto>>.Success(await db.NonWorkingDays.AsNoTracking()
            .OrderByDescending(static d => d.Day)
            .Select(static d => new NonWorkingDayDto(d.Id, d.Day, d.Name))
            .ToListAsync(cancellationToken));
}
