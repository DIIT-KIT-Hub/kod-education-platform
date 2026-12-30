using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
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
/// <param name="calendars">Reads the working days.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionDesk(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentAccess access,
    DocumentVisibility visibility,
    IAccessScope accessScope,
    Catalog catalog,
    WorkCalendars calendars,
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
    /// The error code of a last day given both as a day and as a number of working days, or as no number the rules take.
    /// </summary>
    public const string DueErrorCode = "resolution_due";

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

        var resolutions = await ModelRules.InSnapshotAsync(
            db,
            ct => db.Resolutions
                .Include(static r => r.Assignees)
                .ThenInclude(static a => a.Answers)
                .AsSplitQuery()
                .Where(r => r.DocumentId == documentId)
                .ToListAsync(ct),
            cancellationToken);
        var tree = new ResolutionTree(resolutions);
        var absent = await ActiveAbsences.On(db, DeadlineRules.DayOf(moment))
            .Where(a => a.SubstituteId == me)
            .Select(static a => a.MemberId)
            .ToListAsync(cancellationToken);
        var manages = (await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken)).Contains(reading.Document.OrganizationUnitId);
        var readable = reading.IsWhole || manages
            ? resolutions.Select(static r => r.Id).ToHashSet()
            : tree.ReadableBy(r => r.AuthorId == me || (r.IsIssued && r.State != ResolutionState.Cancelled && r.Assignees.Any(a => a.UserId == me || a.ReportedById == me || (r.State == ResolutionState.Active && a.IsAwaited && absent.Contains(a.UserId)))));

        // One that was never signed though it had to be is its author's draft, whoever else reads the document whole.
        readable.ExceptWith(resolutions.Where(r => !r.IsIssued && r.AuthorId != me && !manages).Select(static r => r.Id));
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
    /// Adds a resolution to a document. The view may be older than what others added meanwhile, so they are counted again in
    /// the transaction that saves it, one at a time.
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
            return TooMany();
        }

        if (await CheckPeopleAsync(draft.People.Select(static p => p.UserId), cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var (day, wrongDay) = await FindDueAsync(draft.DueOn, draft.WorkingDays, view.Moment, cancellationToken);
        if (wrongDay is not null)
        {
            return wrongDay;
        }

        var requiresSignature = await RequiresSignatureAsync(view.Document, cancellationToken);
        var documentId = view.Document.Id;
        var began = false;
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                if (began)
                {
                    throw new DbUpdateConcurrencyException("The save was interrupted; the resolutions have to be read again.");
                }

                began = true;
                await CountLimits.LockAsync(db, "resolutions", documentId, ct);
                if (await db.Resolutions.CountAsync(r => r.DocumentId == documentId, ct) >= Resolution.MaxPerDocument)
                {
                    return TooMany();
                }

                var resolution = new Resolution(documentId, parent, view.UserId, draft.Text, day, draft.IsControlled, draft.People, view.Moment, requiresSignature);
                db.Resolutions.Add(resolution);
                Record(action, resolution, view.Document);
                await db.SaveChangesAsync(ct);
                return resolution.Id;
            },
            async (created, ct) => created.IsSuccess && await db.Resolutions.AnyAsync(r => r.Id == created.Value, ct),
            cancellationToken));
    }

    /// <summary>
    /// Whether the resolutions on a document must be signed: its type says so.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they must.</returns>
    public Task<bool> RequiresSignatureAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var type = document.DocumentTypeId;
        return db.DocumentTypes.AsNoTracking().AnyAsync(t => t.Id == type && t.RequiresSignedResolutions, cancellationToken);
    }

    /// <summary>
    /// Finds the last day somebody asked for: a day, or a number of working days counted from today, which itself is not
    /// counted.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="workingDays">The number of working days instead of it.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The day, if there is one, or the refusal.</returns>
    public async Task<(DateOnly? Day, Error? Refusal)> FindDueAsync(DateOnly? day, int? workingDays, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        if (workingDays is not { } count)
        {
            return (day, null);
        }

        if (day is not null)
        {
            return (null, Error.Validation(Texts.T("Вкажіть строк або днем, або кількістю робочих днів, а не обома способами."), DueErrorCode));
        }

        if (count is < 1 or > Resolution.MaxWorkingDays)
        {
            return (null, Error.Validation(Texts.T("Кількість робочих днів має бути від 1 до {0}.", Resolution.MaxWorkingDays), DueErrorCode));
        }

        var calendar = await calendars.GetAsync(cancellationToken);
        return (calendar.After(DeadlineRules.DayOf(moment), count), null);
    }

    /// <summary>
    /// Refuses a signature that is not the user's to make: only the author signs, never a substitute, and gives a draft to
    /// its people only while they could write it anew. The document must be with its participants or completed, so the
    /// statement names the very file and title everybody reads.
    /// </summary>
    /// <param name="view">The resolutions of the document.</param>
    /// <param name="resolution">The resolution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckSignerAsync(ResolutionView view, Resolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.AuthorId != view.UserId)
        {
            return Error.Forbidden(Texts.T("Підписати доручення може лише його автор."));
        }

        if (!TakesResolutions(view.Document))
        {
            return Error.Conflict(Texts.T("Підписати доручення можна, лише коли документ надіслано, підписано або погоджено."), ClosedErrorCode);
        }

        if (resolution.State != ResolutionState.Draft)
        {
            return null;
        }

        var mayGive = view.Tree.Find(resolution.ParentId) is { } parent
            ? parent.Responsible.UserId == view.UserId
            : await MayWriteAsync(view.Document, cancellationToken);
        return mayGive
            ? await CheckPeopleAsync(resolution.Assignees.Select(static a => a.UserId), cancellationToken)
            : Error.Forbidden(Texts.T("Ви більше не можете давати це доручення. Скасуйте чернетку."));
    }

    /// <summary>
    /// Changes a resolution the user was shown. One that went on meanwhile answers 409: they decided about another state.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="revision">The revision they were shown; <see langword="null"/> when the change itself checks what it is about.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change: its refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<Result> ChangeAsync(Guid id, int? revision, string action, Func<ResolutionView, Resolution, Task<Error?>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (await FindAsync(id, cancellationToken) is not (var view, var resolution))
        {
            return NotFound();
        }

        if (revision is { } shown && resolution.Revision != shown)
        {
            return Error.Concurrency();
        }

        var before = resolution.Revision;
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (await change(view, resolution) is { } refusal)
            {
                return refusal;
            }

            if (resolution.Revision == before)
            {
                return Result.Success();
            }

            Record(action, resolution, view.Document);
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
    /// The error of one resolution more than a document takes.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error TooMany()
        => Error.Validation(Texts.T("Один документ може мати щонайбільше {0} доручень.", Resolution.MaxPerDocument), LimitErrorCode);

    /// <summary>
    /// Audits a change with the document it is about, so that its history tells of it; of a draft the history tells nothing,
    /// since its readers do not see it.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="resolution">The resolution as it is after the change.</param>
    /// <param name="document">The document.</param>
    private void Record(string action, Resolution resolution, Document document)
        => audit.Add(resolution.IsIssued ? action : AuditActions.ResolutionDrafted, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
}
