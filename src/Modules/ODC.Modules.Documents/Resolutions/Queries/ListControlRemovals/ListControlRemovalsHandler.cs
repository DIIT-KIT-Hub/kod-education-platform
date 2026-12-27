using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Queries.GetControlBoard;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ListControlRemovals;

/// <summary>
/// Reads a page of what was taken off control. A resolution taken off, on and off again stands there twice.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="register">Finds the changes.</param>
/// <param name="rows">Describes the resolutions.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ListControlRemovalsHandler(OrganizationDbContext db, ResolutionRegister register, ResolutionRows rows, TimeProvider timeProvider)
    : IRequestHandler<ListControlRemovalsQuery, Result<PagedResult<ControlRemovalDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<ControlRemovalDto>>> HandleAsync(ListControlRemovalsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var days = request.Days ?? GetControlBoardHandler.DefaultDays;
        if (!GetControlBoardHandler.IsPeriod(days))
        {
            return Error.Validation(Texts.T("Оберіть період: 30, 90 або 365 днів."));
        }

        var from = DeadlineRules.DayOf(timeProvider.GetUtcNow()).AddDays(1 - days);
        var found = await register.FindRemovalsAsync(from, cancellationToken);
        var page = await register.SortRemovals(found, request).ToPagedResultAsync(
            static changes => changes.Select(static c => new
            {
                c.Id,
                c.ResolutionId,
                c.ChangedAt,
                c.Reason,
                By = new UserRefDto(c.UserId, c.User!.LastName + " " + c.User.FirstName + (c.User.MiddleName != null ? " " + c.User.MiddleName : string.Empty), c.User.PhotoId),
            }),
            request,
            cancellationToken);
        var ids = page.Items.Select(static c => c.ResolutionId).Distinct().ToList();
        var resolutions = await db.Resolutions.AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        var described = (await rows.DescribeAsync(resolutions, cancellationToken)).ToDictionary(static r => r.Id);
        List<ControlRemovalDto> items = [];
        foreach (var change in page.Items)
        {
            // One deleted with its document between the two reads is left out.
            if (described.TryGetValue(change.ResolutionId, out var resolution))
            {
                items.Add(new ControlRemovalDto(change.Id, resolution, change.By, change.ChangedAt, change.Reason ?? string.Empty));
            }
        }

        return new PagedResult<ControlRemovalDto>(items, page.Page, page.PageSize, page.TotalCount);
    }
}
