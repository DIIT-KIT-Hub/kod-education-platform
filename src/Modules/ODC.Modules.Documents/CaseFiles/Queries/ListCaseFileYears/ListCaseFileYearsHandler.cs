using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileYears;

/// <summary>
/// Reads the years of the cases the user sees.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
internal sealed class ListCaseFileYearsHandler(OrganizationDbContext db, CaseFileDesk desk) : IRequestHandler<ListCaseFileYearsQuery, IReadOnlyList<int>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> HandleAsync(ListCaseFileYearsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await desk.GetViewScopeAsync(cancellationToken);
        return await CaseFileDesk.Within(db.CaseFiles.AsNoTracking(), scope)
            .Select(static c => c.Year)
            .Distinct()
            .OrderByDescending(static year => year)
            .ToListAsync(cancellationToken);
    }
}
