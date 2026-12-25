using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// A round of acquaintance: a completed document is brought to the notice of up to <see cref="MaxRecipients"/> people without
/// touching its route or its signatures. The people are named when the round begins and only added on purpose; the round
/// remembers the units, positions and groups they were chosen by, so it can tell who joined them since.
/// </summary>
public sealed class AcquaintanceRound : Entity
{
    /// <summary>
    /// The most people of a round.
    /// </summary>
    public const int MaxRecipients = 2000;

    /// <summary>
    /// The longest note.
    /// </summary>
    public const int NoteMaxLength = 500;

    /// <summary>
    /// How many people a batch has: they are told batch by batch (<see cref="AcquaintanceEntry.Batch"/>).
    /// </summary>
    public const int BatchSize = 200;

    /// <summary>
    /// What the recipients were chosen by.
    /// </summary>
    private readonly List<AcquaintanceSource> _sources = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceRound"/> class that asks nobody yet.
    /// </summary>
    /// <param name="documentId">The document (a main one: its annexes are read with it).</param>
    /// <param name="startedById">Who starts it.</param>
    /// <param name="dueDay">The last day in Kyiv time, if there is one.</param>
    /// <param name="note">What the people are told, if anything.</param>
    /// <param name="requiresSignature">Whether the acknowledgement is signed with a qualified signature.</param>
    /// <param name="now">The current moment.</param>
    public AcquaintanceRound(Guid documentId, Guid startedById, DateOnly? dueDay, string? note, bool requiresSignature, DateTimeOffset now)
    {
        if (dueDay is { } day)
        {
            var ahead = day.DayNumber - DeadlineRules.DayOf(now).DayNumber;
            if (ahead < 0)
            {
                throw new DomainException(Texts.T("Строк ознайомлення не може бути в минулому."));
            }

            if (ahead > DeadlineRules.MaxDays)
            {
                throw new DomainException(Texts.T("Строк ознайомлення може бути щонайбільше через {0} днів.", DeadlineRules.MaxDays));
            }

            DueAt = DeadlineRules.EndOf(day);
        }

        DocumentId = documentId;
        StartedById = startedById;
        StartedAt = now;
        Note = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        RequiresSignature = requiresSignature;
        State = AcquaintanceRoundState.Open;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceRound"/> class for EF Core materialization.
    /// </summary>
    private AcquaintanceRound()
    {
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets who started the round.
    /// </summary>
    public Guid StartedById { get; private set; }

    /// <summary>
    /// Gets when it began.
    /// </summary>
    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>
    /// Gets the end of the last day, if there is one. It decides nothing: whoever is late still acknowledges.
    /// </summary>
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>
    /// Gets what the people are told.
    /// </summary>
    [AuditMask]
    public string? Note { get; private set; }

    /// <summary>
    /// Gets a value indicating whether an acknowledgement is signed with a qualified signature.
    /// </summary>
    public bool RequiresSignature { get; private set; }

    /// <summary>
    /// Gets whether the round still asks.
    /// </summary>
    public AcquaintanceRoundState State { get; private set; }

    /// <summary>
    /// Gets when it was closed.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets who closed it.
    /// </summary>
    public Guid? ClosedById { get; private set; }

    /// <summary>
    /// Gets when the last of its people acknowledged the document; empty again once somebody is added.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>
    /// Gets how many batches of people were added.
    /// </summary>
    public int Batches { get; private set; }

    /// <summary>
    /// Gets what the recipients were chosen by (people named one by one are not kept here: they are the entries).
    /// </summary>
    public IReadOnlyCollection<AcquaintanceSource> Sources => _sources;

    /// <summary>
    /// Remembers what the recipients were chosen by.
    /// </summary>
    /// <param name="source">The unit, the position or the group.</param>
    internal void AddSource(AcquaintanceSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _sources.Add(source);
    }

    /// <summary>
    /// Adds people, in batches, and tells of them.
    /// </summary>
    /// <param name="people">The people, nobody of whom is in the round yet.</param>
    /// <param name="already">How many people the round has.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>Their places in the round, to be saved with it.</returns>
    internal List<AcquaintanceEntry> Add(IReadOnlyCollection<AcquaintanceRecipient> people, int already, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(people);
        EnsureOpen();
        if (people.Count == 0)
        {
            throw new DomainException(Texts.T("Немає кого ознайомлювати: оберіть інших людей."));
        }

        if (already + people.Count > MaxRecipients)
        {
            throw new DomainException(Texts.T("В одному ознайомленні може бути щонайбільше {0} людей.", MaxRecipients));
        }

        var first = Batches + 1;
        var entries = new List<AcquaintanceEntry>(people.Count);
        foreach (var batch in people.Chunk(BatchSize))
        {
            Batches++;
            entries.AddRange(batch.Select(person => new AcquaintanceEntry(this, person, Batches, now)));
        }

        CompletedAt = null;
        Raise(new AcquaintanceRequested(Id, first, Batches));
        return entries;
    }

    /// <summary>
    /// Marks that nobody is left to acknowledge the document.
    /// </summary>
    /// <param name="now">The current moment.</param>
    internal void Complete(DateTimeOffset now)
    {
        if (CompletedAt is null)
        {
            CompletedAt = now;
            Raise(new AcquaintanceCompleted(Id));
        }
    }

    /// <summary>
    /// Reminds those who have not acknowledged the document, once a day at most.
    /// </summary>
    /// <param name="kind">Why they are reminded.</param>
    /// <param name="addedBefore">Only people added before this moment.</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The mark of the reminder, to be saved with the round: its day is unique.</returns>
    internal AcquaintanceNotice Remind(AcquaintanceNoticeKind kind, DateTimeOffset addedBefore, DateTimeOffset now)
    {
        EnsureOpen();
        Raise(new AcquaintanceReminderDue(Id, addedBefore));
        return new AcquaintanceNotice(Id, DeadlineRules.DayOf(now), kind);
    }

    /// <summary>
    /// Stops asking.
    /// </summary>
    /// <param name="userId">Who closes it.</param>
    /// <param name="now">The current moment.</param>
    internal void Close(Guid userId, DateTimeOffset now)
    {
        EnsureOpen();
        State = AcquaintanceRoundState.Closed;
        ClosedAt = now;
        ClosedById = userId;
        Raise(new AcquaintanceClosed(Id));
    }

    /// <summary>
    /// Refuses a change of a closed round.
    /// </summary>
    private void EnsureOpen()
    {
        if (State != AcquaintanceRoundState.Open)
        {
            throw new DomainException(Texts.T("Це ознайомлення вже закрито."));
        }
    }
}
