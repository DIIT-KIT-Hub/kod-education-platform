using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// Finds resolutions for the lists, the control board and the export alike (scoped). Whatever is asked for, only those on
/// documents the user sees are found, and a guest finds none.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionRegister(OrganizationDbContext db, ICurrentUser currentUser, DocumentVisibility visibility, IAccessScope accessScope, TimeProvider timeProvider)
{
    /// <summary>
    /// How many days ahead a last day counts as coming soon.
    /// </summary>
    public const int SoonDays = 3;

    /// <summary>
    /// Finds the resolutions of a list, sorted.
    /// </summary>
    /// <param name="scope">Whose.</param>
    /// <param name="state">In which state (<see langword="null"/> for every one).</param>
    /// <param name="search">A part of the text, or of the document's number or title.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolutions.</returns>
    public async Task<IQueryable<Resolution>> FindAsync(ResolutionListScope scope, ResolutionListState? state, string? search, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || visibility.IsGuest)
        {
            return db.Resolutions.AsNoTracking().Where(static _ => false);
        }

        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var resolutions = scope switch
        {
            ResolutionListScope.Assigned => AssignedIn(db.Resolutions.AsNoTracking(), me, state, today),
            ResolutionListScope.Issued => InState(db.Resolutions.AsNoTracking().Where(r => r.AuthorId == me), state, today),
            _ => InState(await FindControlledAsync(cancellationToken), state, today),
        };
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        resolutions = resolutions.Where(r => documents.Any(d => d.Id == r.DocumentId));
        if (search is not null)
        {
            var pattern = SearchPattern.Containing(search);
            var withheld = await visibility.GetWithheldAsync(cancellationToken);
            var all = db.Documents;
            resolutions = resolutions.Where(r => EF.Functions.ILike(r.Text, pattern, SearchPattern.Escape)
                || all.Any(d => d.Id == r.DocumentId
                    && ((d.RegistrationNumber != null && EF.Functions.ILike(d.RegistrationNumber, pattern, SearchPattern.Escape))
                        || EF.Functions.ILike(withheld.Contains(d.Id) ? d.SentVersion!.Title : d.Title, pattern, SearchPattern.Escape))));
        }

        // What still waits begins with the closest day; what is over, or everything at once, with the newest.
        return state is null or ResolutionListState.Done
            ? resolutions.OrderByDescending(static r => r.CreatedAt).ThenBy(static r => r.Id)
            : resolutions.OrderBy(static r => r.DueOn == null).ThenBy(static r => r.DueOn).ThenBy(static r => r.Id);
    }

    /// <summary>
    /// Finds when resolutions the user watches were taken off control, the latest first.
    /// </summary>
    /// <param name="from">The first day, in Kyiv time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changes, of resolutions on documents the user sees.</returns>
    public async Task<IQueryable<ResolutionControlChange>> FindRemovalsAsync(DateOnly from, CancellationToken cancellationToken)
    {
        var changes = db.ResolutionControlChanges.AsNoTracking();
        if (currentUser.Id is null || visibility.IsGuest)
        {
            return changes.Where(static _ => false);
        }

        // Of a draft its author alone knows.
        var given = db.Resolutions.AsNoTracking().Where(static r => !r.RequiresSignature || r.SignedWording != null);
        var watched = await WatchedAsync(given, cancellationToken);
        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var start = KyivTime.StartOfDay(from);
        return changes
            .Where(c => !c.IsControlled && c.ChangedAt >= start)
            .Where(c => watched.Any(r => r.Id == c.ResolutionId && documents.Any(d => d.Id == r.DocumentId)))
            .OrderByDescending(static c => c.ChangedAt)
            .ThenBy(static c => c.Id);
    }

    /// <summary>
    /// Sorts found resolutions by the column of the list a person chose.
    /// </summary>
    /// <param name="resolutions">The resolutions in the order of their list.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The sorted resolutions, or the same ones when no column was chosen.</returns>
    public IQueryable<Resolution> Sort(IQueryable<Resolution> resolutions, PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var people = db.ResolutionAssignees;
        return request.SortBy switch
        {
            "text" => resolutions.OrderByDirection(static r => r.Text, request.IsDescending).ThenById(),

            // The states are stored by their names; an open one with a report comes after those still carried out, as its badge says.
            "state" => resolutions.OrderByDirection(
                static r => r.State == ResolutionState.Draft ? 0 : r.State == ResolutionState.Done ? 3 : r.State == ResolutionState.Cancelled ? 4 : r.Assignees.Any(a => a.State == ResolutionPartState.Reported) ? 2 : 1,
                request.IsDescending).ThenById(),
            "due" => resolutions.OrderByColumn(static r => r.DueOn, request.IsDescending).ThenById(),
            "author" => resolutions.OrderByDirection(static r => r.Author!.LastName + " " + r.Author.FirstName, request.IsDescending).ThenById(),
            "responsible" => resolutions.OrderByColumn(
                r => people.Where(a => a.ResolutionId == r.Id && a.Part == ResolutionPart.Responsible).Select(static a => a.User!.LastName + " " + a.User.FirstName).FirstOrDefault(),
                request.IsDescending).ThenById(),
            _ => resolutions,
        };
    }

    /// <summary>
    /// Sorts found removals from control by the column of the list a person chose.
    /// </summary>
    /// <param name="changes">The removals, the latest first.</param>
    /// <param name="request">The sorting.</param>
    /// <returns>The sorted removals, or the same ones when no column was chosen.</returns>
    public IQueryable<ResolutionControlChange> SortRemovals(IQueryable<ResolutionControlChange> changes, PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var resolutions = db.Resolutions;
        return request.SortBy switch
        {
            "text" => changes.OrderByColumn(c => resolutions.Where(r => r.Id == c.ResolutionId).Select(static r => r.Text).FirstOrDefault(), request.IsDescending).ThenById(),
            "by" => changes.OrderByDirection(static c => c.User!.LastName + " " + c.User.FirstName, request.IsDescending).ThenById(),
            "removedAt" => changes.OrderByDirection(static c => c.ChangedAt, request.IsDescending).ThenById(),
            "reason" => changes.OrderByColumn(static c => c.Reason, request.IsDescending).ThenById(),
            _ => changes,
        };
    }

    /// <summary>
    /// Narrows resolutions to a state as their author and the control see it.
    /// </summary>
    /// <param name="resolutions">The resolutions.</param>
    /// <param name="state">The state.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <returns>Those in the state.</returns>
    private static IQueryable<Resolution> InState(IQueryable<Resolution> resolutions, ResolutionListState? state, DateOnly today)
    {
        var soon = today.AddDays(SoonDays);
        return state switch
        {
            ResolutionListState.ToDo => resolutions.Where(static r => r.State == ResolutionState.Active && r.ExecutedOn == null),
            ResolutionListState.Overdue => resolutions.Where(r => r.State == ResolutionState.Active && r.ExecutedOn == null && r.DueOn < today),
            ResolutionListState.Soon => resolutions.Where(r => r.State == ResolutionState.Active && r.ExecutedOn == null && r.DueOn >= today && r.DueOn <= soon),
            ResolutionListState.Reported => resolutions.Where(static r => r.State == ResolutionState.Active && r.Assignees.Any(a => a.State == ResolutionPartState.Reported)),
            ResolutionListState.Done => resolutions.Where(static r => r.State == ResolutionState.Done),
            ResolutionListState.Draft => resolutions.Where(static r => r.State == ResolutionState.Draft),
            _ => resolutions,
        };
    }

    /// <summary>
    /// Finds the resolutions under control in the units the user watches, those called off and the drafts aside.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolutions, on documents the user may not see.</returns>
    private Task<IQueryable<Resolution>> FindControlledAsync(CancellationToken cancellationToken)
        => WatchedAsync(
            db.Resolutions.AsNoTracking().Where(static r => r.IsControlled && r.State != ResolutionState.Cancelled && r.State != ResolutionState.Draft),
            cancellationToken);

    /// <summary>
    /// Narrows resolutions to those in the units where a position of the user grants <c>documents.control</c> or
    /// <c>documents.manage</c>.
    /// </summary>
    /// <param name="resolutions">The resolutions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The resolutions, on documents the user may not see.</returns>
    private async Task<IQueryable<Resolution>> WatchedAsync(IQueryable<Resolution> resolutions, CancellationToken cancellationToken)
    {
        var control = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Control, cancellationToken);
        var manage = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (control.Units is not { } first || manage.Units is not { } second)
        {
            return resolutions;
        }

        var units = first.Union(second).ToList();
        var documents = db.Documents;
        return resolutions.Where(r => documents.Any(d => d.Id == r.DocumentId && units.Contains(d.OrganizationUnitId)));
    }

    /// <summary>
    /// Narrows resolutions to those in which something is, or was, asked of the user.
    /// </summary>
    /// <param name="resolutions">The resolutions.</param>
    /// <param name="me">The user.</param>
    /// <param name="state">The state of their part.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <returns>Those of the user.</returns>
    private IQueryable<Resolution> AssignedIn(IQueryable<Resolution> resolutions, Guid me, ResolutionListState? state, DateOnly today)
    {
        var parts = ResolutionParts.Of(db, me, today);
        if (state is ResolutionListState.ToDo or ResolutionListState.Overdue or ResolutionListState.Soon)
        {
            parts = ResolutionParts.AwaitedFrom(db, me, today);
        }

        var soon = today.AddDays(SoonDays);
        parts = state switch
        {
            ResolutionListState.Overdue => parts.Where(a => a.DueOn < today),
            ResolutionListState.Soon => parts.Where(a => a.DueOn >= today && a.DueOn <= soon),
            ResolutionListState.Reported => parts.Where(static a => a.State == ResolutionPartState.Reported && a.Resolution!.State == ResolutionState.Active),
            ResolutionListState.Done => parts.Where(static a => a.Resolution!.State == ResolutionState.Done),
            ResolutionListState.Draft => parts.Where(static _ => false),
            _ => parts,
        };
        var found = parts.Select(static a => a.ResolutionId);
        return resolutions.Where(r => found.Contains(r.Id));
    }
}
