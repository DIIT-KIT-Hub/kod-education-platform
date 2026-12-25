using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// The shared rules of the resolutions (scoped): who writes one, whom it may be given to, who reads which of them, and
/// how a change is made. A guest has nothing to do with them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">How much of a document the user reads.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="catalog">The shared catalogs (whose roles open documents).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionDesk(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    DocumentVisibility visibility,
    IAccessScope accessScope,
    Catalog catalog,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a resolution on a document that is not with its participants or completed.
    /// </summary>
    public const string ClosedErrorCode = "resolutions_closed";

    /// <summary>
    /// The error code of a resolution on an annex.
    /// </summary>
    public const string OnMainErrorCode = "resolution_on_main";

    /// <summary>
    /// The error code of closing a resolution while others under it are open.
    /// </summary>
    public const string OpenBelowErrorCode = "resolution_children_open";

    /// <summary>
    /// The error code of a person who cannot be given a resolution.
    /// </summary>
    public const string PersonErrorCode = "resolution_person";

    /// <summary>
    /// The error code of one resolution more than a document takes.
    /// </summary>
    public const string LimitErrorCode = "resolution_limit";

    /// <summary>
    /// How many open resolutions a refusal names.
    /// </summary>
    private const int MaxNamed = 5;

    /// <summary>
    /// The error of a resolution the user does not see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Доручення не знайдено."));

    /// <summary>
    /// The error of a change that is not the user's to make.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotChange() => Error.Forbidden(Texts.T("Змінити доручення може його автор або людина, яка керує документами, поки воно не закрите."));

    /// <summary>
    /// Whether a document takes resolutions now: it is with its participants, signed or approved.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>Whether it does.</returns>
    public static bool TakesResolutions(Document document)
        => document is { PackageId: null, Status: DocumentStatus.InSigning or DocumentStatus.Signed or DocumentStatus.Approved };

    /// <summary>
    /// Reads the resolutions of a document as the user sees them.
    /// </summary>
    /// <param name="documentId">The document (a main one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The view, or <see langword="null"/> when the user does not see the document.</returns>
    public async Task<ResolutionView?> OpenAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || await access.FindAsync(documentId, cancellationToken) is not { } reading)
        {
            return null;
        }

        var moment = timeProvider.GetUtcNow();
        if (visibility.IsGuest)
        {
            return new ResolutionView(reading.Document, new ResolutionTree([]), new HashSet<Guid>(), me, new HashSet<Guid>(), Manages: false, moment);
        }

        var resolutions = await db.Resolutions
            .Include(static r => r.Assignees)
            .ThenInclude(static a => a.Answers)
            .Where(r => r.DocumentId == documentId)
            .ToListAsync(cancellationToken);
        var tree = new ResolutionTree(resolutions);
        var absent = await ActiveAbsences.On(db, DeadlineRules.DayOf(moment))
            .Where(a => a.SubstituteId == me)
            .Select(static a => a.MemberId)
            .ToListAsync(cancellationToken);
        var manages = (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken)).Contains(reading.Document.OrganizationUnitId);
        var readable = reading.IsWhole || manages
            ? resolutions.Select(static r => r.Id).ToHashSet()
            : tree.ReadableBy(r => r.AuthorId == me || (r.State != ResolutionState.Cancelled && r.Assignees.Any(a => a.UserId == me || a.ReportedById == me || (r.State == ResolutionState.Active && a.IsAwaited && absent.Contains(a.UserId)))));
        return new ResolutionView(reading.Document, tree, readable, me, absent.ToHashSet(), manages, moment);
    }

    /// <summary>
    /// Whether the user writes a resolution on a document they see: a member whose position grants
    /// <c>documents.resolve</c> over its unit.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they do.</returns>
    public async Task<bool> MayWriteAsync(Document document, CancellationToken cancellationToken)
        => !visibility.IsGuest && (await accessScope.GetUnitScopeAsync(Permissions.Documents.Resolve, cancellationToken)).Contains(document.OrganizationUnitId);

    /// <summary>
    /// The people a resolution may be given to: those who work here and open documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    public async Task<IQueryable<Member>> GetPossiblePeopleAsync(CancellationToken cancellationToken)
        => (await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken)).Where(static m => m.IsActive && m.Positions.Any());

    /// <summary>
    /// Refuses people a resolution cannot be given to.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckPeopleAsync(IEnumerable<Guid> people, CancellationToken cancellationToken)
    {
        var asked = people.Distinct().ToList();
        var possible = await (await GetPossiblePeopleAsync(cancellationToken)).CountAsync(m => asked.Contains(m.Id), cancellationToken);
        return possible == asked.Count
            ? null
            : Error.Validation(Texts.T("Доручення можна дати лише працівникам організації, які мають доступ до документів."), PersonErrorCode);
    }

    /// <summary>
    /// Adds a resolution to a document.
    /// </summary>
    /// <param name="view">The resolutions of the document.</param>
    /// <param name="parent">The one it stands under, or <see langword="null"/>.</param>
    /// <param name="draft">What is asked.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new resolution's identifier.</returns>
    public async Task<Result<Guid>> AddAsync(ResolutionView view, Resolution? parent, ResolutionDraft draft, string action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(draft);
        if (view.Tree.Count >= Resolution.MaxPerDocument)
        {
            return Error.Validation(Texts.T("Один документ може мати щонайбільше {0} доручень.", Resolution.MaxPerDocument), LimitErrorCode);
        }

        if (await CheckPeopleAsync(draft.People.Select(static p => p.UserId), cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var resolution = new Resolution(view.Document.Id, parent, view.UserId, draft.Text, draft.DueOn, draft.IsControlled, draft.People, view.Moment);
            db.Resolutions.Add(resolution);
            Record(action, view.Document);
            await db.SaveChangesAsync(cancellationToken);
            return resolution.Id;
        });
    }

    /// <summary>
    /// Changes a resolution the user was shown. One that went on meanwhile answers 409: they decided about another state.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="revision">The revision they were shown.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change: its refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<Result> ChangeAsync(Guid id, int revision, string action, Func<ResolutionView, Resolution, Task<Error?>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (await FindAsync(id, cancellationToken) is not (var view, var resolution))
        {
            return NotFound();
        }

        if (resolution.Revision != revision)
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (await change(view, resolution) is { } refusal)
            {
                return refusal;
            }

            if (resolution.Revision == revision)
            {
                return Result.Success();
            }

            Record(action, view.Document);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Finds a resolution the user reads, with the others of its document.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The view and the resolution, or <see langword="null"/>.</returns>
    public async Task<(ResolutionView View, Resolution Resolution)?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var documentId = await db.Resolutions.AsNoTracking().Where(r => r.Id == id).Select(static r => (Guid?)r.DocumentId).FirstOrDefaultAsync(cancellationToken);
        if (documentId is not { } known || await OpenAsync(known, cancellationToken) is not { } view || !view.Readable.Contains(id) || view.Tree.Find(id) is not { } resolution)
        {
            return null;
        }

        return (view, resolution);
    }

    /// <summary>
    /// Refuses to close a resolution while others under it are open, naming who answers for them.
    /// </summary>
    /// <param name="view">The resolutions of the document.</param>
    /// <param name="resolution">The resolution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckNothingOpenBelowAsync(ResolutionView view, Resolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(resolution);
        var open = view.Tree.OpenUnder(resolution);
        if (open.Count == 0)
        {
            return null;
        }

        var responsible = open.ConvertAll(static r => r.Responsible.UserId);
        var names = await db.Members.AsNoTracking()
            .Where(m => responsible.Contains(m.Id))
            .OrderBy(static m => m.LastName)
            .ThenBy(static m => m.Id)
            .Take(MaxNamed)
            .Select(static m => m.LastName + " " + m.FirstName)
            .ToListAsync(cancellationToken);
        return Error.Conflict(
            Texts.T("Спершу завершіть або скасуйте передані доручення ({0}). Відповідальні: {1}.", open.Count, string.Join(", ", names)),
            OpenBelowErrorCode);
    }

    /// <summary>
    /// Audits a change with the document it is about, so that its history tells of it.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="document">The document.</param>
    private void Record(string action, Document document) => audit.Add(action, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
}
