using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// An act of destruction (aggregate root): the only way a completed document leaves the cabinet. It takes three different
/// people — who prepares it, who approves it for the expert commission and the head who approves it —, and it is kept for
/// ever with everything it says.
/// </summary>
public sealed class DestructionAct : Entity
{
    /// <summary>
    /// How many cases one act may hold.
    /// </summary>
    public const int MaxCases = 100;

    /// <summary>
    /// How many days after the second approval the act may be carried out.
    /// </summary>
    public const int ExecutionDays = 30;

    /// <summary>
    /// Maximum length of <see cref="Note"/> and <see cref="RefusalReason"/>.
    /// </summary>
    public const int NoteMaxLength = 1000;

    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 16;

    /// <summary>
    /// The cases of the act.
    /// </summary>
    private readonly List<DestructionActCase> _cases = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DestructionAct"/> class.
    /// </summary>
    /// <param name="year">The Kyiv year of the act.</param>
    /// <param name="number">Its number in the year.</param>
    /// <param name="note">What the preparer adds.</param>
    /// <param name="userId">Who prepares it.</param>
    /// <param name="moment">The current moment.</param>
    public DestructionAct(int year, int number, string? note, Guid userId, DateTimeOffset moment)
    {
        Year = year;
        Number = number;
        Note = Guard.OptionalText(note, NoteMaxLength, "Примітки");
        PreparedById = userId;
        PreparedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DestructionAct"/> class for EF Core materialization.
    /// </summary>
    private DestructionAct()
    {
    }

    /// <summary>
    /// Gets the year of the act.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the number of the act in its year.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>
    /// Gets the number as people write it, <c>2026/3</c>; it is typed to carry the act out.
    /// </summary>
    public string Name => NameOf(Year, Number);

    /// <summary>
    /// Gets the state.
    /// </summary>
    public DestructionActState State { get; private set; }

    /// <summary>
    /// Gets what the preparer added.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// Gets who prepared the act.
    /// </summary>
    public Guid PreparedById { get; private set; }

    /// <summary>
    /// Gets who prepared the act (when loaded).
    /// </summary>
    public Member? PreparedBy { get; private set; }

    /// <summary>
    /// Gets when the act was prepared.
    /// </summary>
    public DateTimeOffset PreparedAt { get; private set; }

    /// <summary>
    /// Gets who approved the act for the expert commission.
    /// </summary>
    public Guid? ExpertId { get; private set; }

    /// <summary>
    /// Gets who approved the act for the expert commission (when loaded).
    /// </summary>
    public Member? Expert { get; private set; }

    /// <summary>
    /// Gets when the act was approved for the expert commission.
    /// </summary>
    public DateTimeOffset? ExpertApprovedAt { get; private set; }

    /// <summary>
    /// Gets the head who approved the act.
    /// </summary>
    public Guid? HeadId { get; private set; }

    /// <summary>
    /// Gets the head who approved the act (when loaded).
    /// </summary>
    public Member? Head { get; private set; }

    /// <summary>
    /// Gets when the head approved the act.
    /// </summary>
    public DateTimeOffset? HeadApprovedAt { get; private set; }

    /// <summary>
    /// Gets when the second approval was given.
    /// </summary>
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>
    /// Gets who refused or cancelled the act.
    /// </summary>
    public Guid? EndedById { get; private set; }

    /// <summary>
    /// Gets who refused or cancelled the act (when loaded).
    /// </summary>
    public Member? EndedBy { get; private set; }

    /// <summary>
    /// Gets when the act was refused or cancelled.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// Gets why the act was refused.
    /// </summary>
    public string? RefusalReason { get; private set; }

    /// <summary>
    /// Gets who carried the act out.
    /// </summary>
    public Guid? ExecutedById { get; private set; }

    /// <summary>
    /// Gets who carried the act out (when loaded).
    /// </summary>
    public Member? ExecutedBy { get; private set; }

    /// <summary>
    /// Gets when the execution began.
    /// </summary>
    public DateTimeOffset? ExecutionStartedAt { get; private set; }

    /// <summary>
    /// Gets when nothing was left of the documents.
    /// </summary>
    public DateTimeOffset? ExecutedAt { get; private set; }

    /// <summary>
    /// Gets the cases of the act.
    /// </summary>
    public IReadOnlyCollection<DestructionActCase> Cases => _cases;

    /// <summary>
    /// Gets the moment after which the approved act can no longer be carried out.
    /// </summary>
    public DateTimeOffset? ExpiresAt => ApprovedAt?.AddDays(ExecutionDays);

    /// <summary>
    /// The number of an act as people read and type it.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="number">The number within the year.</param>
    /// <returns>The number, for example <c>2026/3</c>.</returns>
    public static string NameOf(int year, int number) => string.Create(CultureInfo.InvariantCulture, $"{year}/{number}");

    /// <summary>
    /// The refusal of a second part played by one person.
    /// </summary>
    /// <returns>The text.</returns>
    public static string SamePersonMessage() => Texts.T("Акт готують і погоджують три різні людини. Ви вже берете участь у цьому акті.");

    /// <summary>
    /// Whether a person already plays a part in the act: nobody plays two.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <returns>Whether they do.</returns>
    public bool Involves(Guid userId) => PreparedById == userId || ExpertId == userId || HeadId == userId;

    /// <summary>
    /// Whether the approval of one capacity is still missing.
    /// </summary>
    /// <param name="approver">The capacity.</param>
    /// <returns>Whether it is.</returns>
    public bool Awaits(DestructionApprover approver)
        => State == DestructionActState.Pending && (approver == DestructionApprover.Expert ? ExpertId is null : HeadId is null);

    /// <summary>
    /// Approves the act.
    /// </summary>
    /// <param name="approver">In what capacity.</param>
    /// <param name="userId">Who approves.</param>
    /// <param name="moment">The current moment.</param>
    public void Approve(DestructionApprover approver, Guid userId, DateTimeOffset moment)
    {
        if (!Awaits(approver))
        {
            throw new DomainException(Texts.T("Акт уже не очікує на це погодження."));
        }

        if (Involves(userId))
        {
            throw new DomainException(SamePersonMessage());
        }

        if (approver == DestructionApprover.Expert)
        {
            ExpertId = userId;
            ExpertApprovedAt = moment;
        }
        else
        {
            HeadId = userId;
            HeadApprovedAt = moment;
        }

        if (ExpertId is not null && HeadId is not null)
        {
            State = DestructionActState.Approved;
            ApprovedAt = moment;
        }
    }

    /// <summary>
    /// Refuses the act.
    /// </summary>
    /// <param name="userId">Who refuses.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    public void Refuse(Guid userId, string reason, DateTimeOffset moment)
    {
        if (State != DestructionActState.Pending)
        {
            throw new DomainException(Texts.T("Акт уже не очікує на це погодження."));
        }

        if (Involves(userId))
        {
            throw new DomainException(SamePersonMessage());
        }

        RefusalReason = Guard.Text(reason, NoteMaxLength, "Причина");
        End(DestructionActState.Refused, userId, moment);
    }

    /// <summary>
    /// Calls the act off before it is carried out.
    /// </summary>
    /// <param name="userId">Who calls it off.</param>
    /// <param name="moment">The current moment.</param>
    public void Cancel(Guid userId, DateTimeOffset moment)
    {
        if (State is not (DestructionActState.Pending or DestructionActState.Approved))
        {
            throw new DomainException(Texts.T("Скасувати можна лише акт, який ще не виконують."));
        }

        End(DestructionActState.Cancelled, userId, moment);
    }

    /// <summary>
    /// Whether a person may carry the act out: the one who prepared it or the head who approved it, in time.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether they may.</returns>
    public bool CanExecute(Guid userId, DateTimeOffset moment)
        => State == DestructionActState.Approved && (userId == PreparedById || userId == HeadId) && moment <= ExpiresAt;

    /// <summary>
    /// Begins carrying the act out. Every rule is checked again here, whatever the state says.
    /// </summary>
    /// <param name="userId">Who carries it out.</param>
    /// <param name="typedNumber">The number of the act as they typed it.</param>
    /// <param name="moment">The current moment.</param>
    public void BeginExecution(Guid userId, string typedNumber, DateTimeOffset moment)
    {
        if (State != DestructionActState.Approved || ExpertId is not { } expert || HeadId is not { } head || ExpiresAt is not { } last)
        {
            throw new DomainException(Texts.T("Виконати можна лише акт із двома погодженнями."));
        }

        if (expert == head || expert == PreparedById || head == PreparedById)
        {
            throw new DomainException(SamePersonMessage());
        }

        if (moment > last)
        {
            throw new DomainException(Texts.T("Минуло понад {0} днів від погодження. Скасуйте акт і підготуйте новий.", ExecutionDays));
        }

        if (userId != PreparedById && userId != head)
        {
            throw new DomainException(Texts.T("Виконати акт може той, хто його підготував, або керівник, який його погодив."));
        }

        if (!string.Equals(typedNumber?.Trim(), Name, StringComparison.Ordinal))
        {
            throw new DomainException(Texts.T("Введіть номер акта точно так, як його показано: {0}.", Name));
        }

        State = DestructionActState.Executing;
        ExecutedById = userId;
        ExecutionStartedAt = moment;
    }

    /// <summary>
    /// Adds a case.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    internal void Add(CaseFile caseFile)
    {
        if (_cases.Count >= MaxCases)
        {
            throw new DomainException(Texts.T("В одному акті може бути щонайбільше {0} справ.", MaxCases));
        }

        _cases.Add(new DestructionActCase(Id, caseFile));
    }

    /// <summary>
    /// Records that nothing is left of the documents of every case.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void CompleteExecution(DateTimeOffset moment)
    {
        if (State != DestructionActState.Executing || _cases.Exists(static c => c.DestroyedAt is null))
        {
            throw new InvalidOperationException("The act is not carried out yet.");
        }

        State = DestructionActState.Executed;
        ExecutedAt = moment;
    }

    /// <summary>
    /// Ends the act without carrying it out.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="userId">Who ends it.</param>
    /// <param name="moment">The current moment.</param>
    private void End(DestructionActState state, Guid userId, DateTimeOffset moment)
    {
        State = state;
        EndedById = userId;
        EndedAt = moment;
    }
}
