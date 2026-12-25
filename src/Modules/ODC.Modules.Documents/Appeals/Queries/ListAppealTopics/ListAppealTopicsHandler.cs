using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.ListAppealTopics;

/// <summary>
/// Reads the topics in their order.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ListAppealTopicsHandler(OrganizationDbContext db) : IRequestHandler<ListAppealTopicsQuery, Result<IReadOnlyList<AppealTopicDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AppealTopicDto>>> HandleAsync(ListAppealTopicsQuery request, CancellationToken cancellationToken)
        => Result<IReadOnlyList<AppealTopicDto>>.Success(await db.AppealTopics.AsNoTracking()
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new AppealTopicDto(t.Id, t.Name, t.SortOrder, t.IsActive))
            .ToListAsync(cancellationToken));
}
