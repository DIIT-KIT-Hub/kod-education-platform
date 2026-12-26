using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Finds the appeals of a list (scoped): what the user reads, narrowed by the filters.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which units are organizations).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealRegister(OrganizationDbContext db, Catalog catalog, TimeProvider timeProvider)
{
    /// <summary>
    /// The appeals of a list in its order: those that wait for an answer by their deadline, all of them the newest first.
    /// </summary>
    /// <param name="reader">What the user reads.</param>
    /// <param name="filter">The filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ordered query.</returns>
    public async Task<IQueryable<Appeal>> FindAsync(AppealReader reader, AppealSearchRequestDto filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(filter);
        var now = timeProvider.GetUtcNow();
        var view = filter.View ?? AppealListView.InWork;
        var appeals = reader.Visible(db.Appeals.AsNoTracking());
        appeals = view switch
        {
            AppealListView.InWork => appeals.Where(static a => a.ClosedAt == null),
            AppealListView.Overdue => appeals.Where(a => (a.State == AppealState.Registered || a.State == AppealState.InWork || a.State == AppealState.Extended) && a.DueAt < now),
            AppealListView.Controlled => appeals.Where(static a => a.ClosedAt == null && a.IsControlled),
            _ => appeals,
        };
        appeals = Narrow(filter.IsMine == true ? reader.CarriedOut(appeals) : appeals, filter);
        if (filter.UnitId is { } unit)
        {
            var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
            List<Guid> units = [.. hierarchy.WithDescendants([unit])];
            appeals = appeals.Where(a => units.Contains(a.ResponsibleUnitId));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            appeals = Search(appeals, reader, filter.Search.Trim());
        }

        return view == AppealListView.All
            ? appeals.OrderByDescending(static a => a.RegisteredAt).ThenByDescending(static a => a.Id)
            : appeals.OrderBy(static a => a.DueAt).ThenBy(static a => a.Id);
    }

    /// <summary>
    /// Narrows the appeals by what is chosen from lists.
    /// </summary>
    /// <param name="appeals">The appeals.</param>
    /// <param name="filter">The filters.</param>
    /// <returns>The narrowed query.</returns>
    private static IQueryable<Appeal> Narrow(IQueryable<Appeal> appeals, AppealSearchRequestDto filter)
    {
        if (filter.Kind is { } kind)
        {
            appeals = appeals.Where(a => a.Kind == kind);
        }

        if (filter.State is { } state)
        {
            appeals = appeals.Where(a => a.State == state);
        }

        if (filter.TopicId is { } topic)
        {
            appeals = appeals.Where(a => a.TopicId == topic);
        }

        if (filter.ExecutorId is { } executor)
        {
            appeals = appeals.Where(a => a.ExecutorId == executor);
        }

        if (filter.RegisteredFrom is { } from)
        {
            appeals = appeals.Where(a => a.RegisteredOn >= from);
        }

        return filter.RegisteredTo is { } to ? appeals.Where(a => a.RegisteredOn <= to) : appeals;
    }

    /// <summary>
    /// Finds a text in the index and the subject, and in the name of the applicant only among the appeals the user manages: a
    /// match by a name they are not shown would tell it.
    /// </summary>
    /// <param name="appeals">The appeals.</param>
    /// <param name="reader">What the user reads.</param>
    /// <param name="term">The text.</param>
    /// <returns>The narrowed query.</returns>
    private static IQueryable<Appeal> Search(IQueryable<Appeal> appeals, AppealReader reader, string term)
    {
        var pattern = SearchPattern.Containing(term);
        if (reader.Managed is null)
        {
            return appeals.Where(a => EF.Functions.ILike(a.Index, pattern, SearchPattern.Escape)
                || EF.Functions.ILike(a.Subject, pattern, SearchPattern.Escape)
                || (a.ApplicantName != null && EF.Functions.ILike(a.ApplicantName, pattern, SearchPattern.Escape)));
        }

        List<Guid> managed = [.. reader.Managed];
        return appeals.Where(a => EF.Functions.ILike(a.Index, pattern, SearchPattern.Escape)
            || EF.Functions.ILike(a.Subject, pattern, SearchPattern.Escape)
            || ((managed.Contains(a.RegistrationUnitId) || managed.Contains(a.ResponsibleUnitId))
                && a.ApplicantName != null
                && EF.Functions.ILike(a.ApplicantName, pattern, SearchPattern.Escape)));
    }
}
