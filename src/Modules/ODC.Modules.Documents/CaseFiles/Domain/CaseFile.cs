using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A case of the nomenclature of one year (aggregate root): completed documents are filed into it while it is open; once it
/// is closed its retention period runs, and it is handed over to the archive or destroyed by an act.
/// </summary>
public sealed class CaseFile : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Index"/>.
    /// </summary>
    public const int IndexMaxLength = 32;

    /// <summary>
    /// Maximum length of <see cref="Title"/>.
    /// </summary>
    public const int TitleMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="ScheduleReference"/>.
    /// </summary>
    public const int ScheduleReferenceMaxLength = 200;

    /// <summary>
    /// Maximum length of <see cref="Notes"/>.
    /// </summary>
    public const int NotesMaxLength = 2000;

    /// <summary>
    /// The earliest year of a nomenclature.
    /// </summary>
    public const int EarliestYear = 1990;

    /// <summary>
    /// The latest year of a nomenclature.
    /// </summary>
    public const int LatestYear = 2100;

    /// <summary>
    /// How many cases the nomenclature of one year holds.
    /// </summary>
    public const int MaxPerYear = 5000;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseFile"/> class.
    /// </summary>
    /// <param name="year">The year of the nomenclature.</param>
    /// <param name="details">The line of the nomenclature.</param>
    public CaseFile(int year, CaseFileDetails details)
        : this()
    {
        if (year is < EarliestYear or > LatestYear)
        {
            throw new DomainException(Texts.T("Вкажіть рік номенклатури від {0} до {1}.", EarliestYear, LatestYear));
        }

        Year = year;
        Describe(details);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseFile"/> class for EF Core materialization.
    /// </summary>
    private CaseFile()
    {
        Index = string.Empty;
        Title = string.Empty;
    }

    /// <summary>
    /// Gets the year of the nomenclature.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the index, unique in its year.
    /// </summary>
    public string Index { get; private set; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// Gets the unit that keeps the case.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the unit that keeps the case (when loaded).
    /// </summary>
    public OrganizationUnit? OrganizationUnit { get; private set; }

    /// <summary>
    /// Gets how the retention period is set.
    /// </summary>
    public CaseRetentionKind RetentionKind { get; private set; }

    /// <summary>
    /// Gets the retention period in years, when it is set so.
    /// </summary>
    public int? RetentionYears { get; private set; }

    /// <summary>
    /// Gets the article of the schedule of documents the period is taken from.
    /// </summary>
    public string? ScheduleReference { get; private set; }

    /// <summary>
    /// Gets the notes.
    /// </summary>
    public string? Notes { get; private set; }

    /// <summary>
    /// Gets the state.
    /// </summary>
    public CaseFileState State { get; private set; }

    /// <summary>
    /// Gets how many documents the case holds, annexes included. Every filing changes it, so a filing and a closing at the
    /// same moment cannot both succeed.
    /// </summary>
    public int DocumentCount { get; private set; }

    /// <summary>
    /// Gets when the case was closed.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets who closed the case.
    /// </summary>
    public Guid? ClosedById { get; private set; }

    /// <summary>
    /// Gets who closed the case (when loaded).
    /// </summary>
    public Member? ClosedBy { get; private set; }

    /// <summary>
    /// Gets the last day the documents must be kept, set at the closing; <see langword="null"/> for a permanent case.
    /// </summary>
    public DateOnly? RetainUntil { get; private set; }

    /// <summary>
    /// Gets when the case was handed over to the archive.
    /// </summary>
    public DateTimeOffset? TransferredAt { get; private set; }

    /// <summary>
    /// Gets who handed the case over.
    /// </summary>
    public Guid? TransferredById { get; private set; }

    /// <summary>
    /// Gets who handed the case over (when loaded).
    /// </summary>
    public Member? TransferredBy { get; private set; }

    /// <summary>
    /// Gets the act of destruction the case is in, while the act stands.
    /// </summary>
    public Guid? DestructionActId { get; private set; }

    /// <summary>
    /// Gets when the documents were destroyed.
    /// </summary>
    public DateTimeOffset? DestroyedAt { get; private set; }

    /// <summary>
    /// Gets when a legal hold on the case or on a document of it was last placed: the change makes a hold and the beginning of
    /// a destruction at the same moment exclude each other.
    /// </summary>
    public DateTimeOffset? HeldAt { get; private set; }

    /// <summary>
    /// Gets how the case is named in messages and in the audit trail.
    /// </summary>
    public string Name => $"{Index} ({Year})";

    /// <summary>
    /// Whether the retention period is over on a day. A permanent case's never is.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>Whether it is.</returns>
    public bool HasExpired(DateOnly today) => State == CaseFileState.Closed && RetentionKind != CaseRetentionKind.Permanent && RetainUntil < today;

    /// <summary>
    /// Changes the line of the nomenclature while the case is open.
    /// </summary>
    /// <param name="details">The line as it becomes.</param>
    public void Update(CaseFileDetails details)
    {
        EnsureOpen();
        Describe(details);
    }

    /// <summary>
    /// Makes the same case for another year, without documents.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <returns>The new case.</returns>
    public CaseFile CopyTo(int year)
        => new(year, new CaseFileDetails(Index, Title, OrganizationUnitId, new CaseRetention(RetentionKind, RetentionYears), ScheduleReference, Notes));

    /// <summary>
    /// Closes the case: it takes no new documents, and its retention period begins on 1 January.
    /// </summary>
    /// <param name="userId">Who closes it.</param>
    /// <param name="moment">The current moment.</param>
    public void Close(Guid userId, DateTimeOffset moment)
    {
        EnsureOpen();
        State = CaseFileState.Closed;
        ClosedAt = moment;
        ClosedById = userId;
        RetainUntil = new CaseRetention(RetentionKind, RetentionYears).LastDay(TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).Year);
    }

    /// <summary>
    /// Records that the case was handed over to the archive. Nothing of it changes or is destroyed afterwards.
    /// </summary>
    /// <param name="userId">Who hands it over.</param>
    /// <param name="moment">The current moment.</param>
    public void Transfer(Guid userId, DateTimeOffset moment)
    {
        if (State != CaseFileState.Closed)
        {
            throw new DomainException(Texts.T("Передати на архівне зберігання можна лише закриту справу."));
        }

        EnsureInNoAct();
        State = CaseFileState.Transferred;
        TransferredAt = moment;
        TransferredById = userId;
    }

    /// <summary>
    /// Counts documents filed into the case.
    /// </summary>
    /// <param name="count">How many.</param>
    internal void Take(int count)
    {
        EnsureOpen();
        DocumentCount += count;
    }

    /// <summary>
    /// Counts documents moved out of the case.
    /// </summary>
    /// <param name="count">How many.</param>
    internal void Release(int count)
    {
        EnsureOpen();
        DocumentCount = Math.Max(0, DocumentCount - count);
    }

    /// <summary>
    /// Notes that a legal hold was placed on the case or on a document of it.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void NoteHold(DateTimeOffset moment)
    {
        if (State is CaseFileState.Destroying or CaseFileState.Destroyed)
        {
            throw new DomainException(Texts.T("Документи справи вже знищують або знищено: заборонити це вже не можна."));
        }

        HeldAt = moment;
    }

    /// <summary>
    /// Puts the case into an act of destruction.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="today">The Kyiv day.</param>
    internal void PutInto(Guid actId, DateOnly today)
    {
        EnsureInNoAct();
        if (RetentionKind == CaseRetentionKind.Permanent)
        {
            throw new DomainException(Texts.T("Справу {0} зберігають постійно: її не можна знищити.", Name));
        }

        if (!HasExpired(today))
        {
            throw new DomainException(Texts.T("Строк зберігання справи {0} ще не минув.", Name));
        }

        DestructionActId = actId;
    }

    /// <summary>
    /// Takes the case out of an act that was refused or cancelled.
    /// </summary>
    /// <param name="actId">The act.</param>
    internal void TakeOut(Guid actId)
    {
        if (DestructionActId == actId && State == CaseFileState.Closed)
        {
            DestructionActId = null;
        }
    }

    /// <summary>
    /// Begins the destruction of the documents by an approved act.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="today">The Kyiv day.</param>
    internal void BeginDestruction(Guid actId, DateOnly today)
    {
        if (DestructionActId != actId || !HasExpired(today))
        {
            throw new DomainException(Texts.T("Строк зберігання справи {0} ще не минув.", Name));
        }

        State = CaseFileState.Destroying;
    }

    /// <summary>
    /// Records that nothing is left of the documents.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void CompleteDestruction(DateTimeOffset moment)
    {
        if (State != CaseFileState.Destroying)
        {
            throw new InvalidOperationException("The case is not being destroyed.");
        }

        State = CaseFileState.Destroyed;
        DestroyedAt = moment;
    }

    /// <summary>
    /// Sets the line of the nomenclature.
    /// </summary>
    /// <param name="details">The line.</param>
    private void Describe(CaseFileDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var retention = details.Retention.EnsureValid();
        Index = Guard.Text(details.Index, IndexMaxLength, "Індекс справи");
        Title = Guard.Text(details.Title, TitleMaxLength, "Заголовок справи");
        OrganizationUnitId = details.OrganizationUnitId;
        RetentionKind = retention.Kind;
        RetentionYears = retention.Years;
        ScheduleReference = Guard.OptionalText(details.ScheduleReference, ScheduleReferenceMaxLength, "Стаття за переліком");
        Notes = Guard.OptionalText(details.Notes, NotesMaxLength, "Примітки");
    }

    /// <summary>
    /// Ensures that the case is open.
    /// </summary>
    private void EnsureOpen()
    {
        if (State != CaseFileState.Open)
        {
            throw new DomainException(Texts.T("Справу {0} закрито: змінити її чи додати до неї документи вже не можна.", Name));
        }
    }

    /// <summary>
    /// Ensures that no act of destruction holds the case.
    /// </summary>
    private void EnsureInNoAct()
    {
        if (DestructionActId is not null)
        {
            throw new DomainException(Texts.T("Справа {0} уже є в акті про знищення.", Name));
        }
    }
}
