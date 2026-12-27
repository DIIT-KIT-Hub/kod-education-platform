using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Maintenance;

/// <summary>
/// One maintenance of the whole cabinet (the master's <c>maintenance_windows</c>; ADR 0011): announced from a moment, it
/// begins by itself at its planned start and closes the cabinet in its mode until a person, the operator or — when it
/// ends as planned — the clock ends it. The planned end is an estimate: a window that outlasts it goes on. At most one
/// window is open at a time; the ended ones stay as the history.
/// </summary>
public sealed class MaintenanceWindow : Entity
{
    /// <summary>
    /// The longest message to the people, in either language.
    /// </summary>
    public const int MessageMaxLength = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceWindow"/> class.
    /// </summary>
    /// <param name="mode">What it closes.</param>
    /// <param name="startsAt">The planned start; a moment that has passed means now.</param>
    /// <param name="endsAt">The planned end.</param>
    /// <param name="announcedFrom">Since when the pages tell of it; never later than the start.</param>
    /// <param name="endsAutomatically">Whether it ends by itself at the planned end.</param>
    /// <param name="messageUk">What the people are told, in Ukrainian, if anything.</param>
    /// <param name="messageEn">The same in English, if anything.</param>
    /// <param name="createdById">The administrator who planned it; nobody for the operator.</param>
    /// <param name="now">The moment.</param>
    /// <param name="longest">The longest window the settings allow.</param>
    public MaintenanceWindow(
        MaintenanceMode mode,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset announcedFrom,
        bool endsAutomatically,
        string? messageUk,
        string? messageEn,
        Guid? createdById,
        DateTimeOffset now,
        TimeSpan longest)
    {
        CreatedAt = now;
        CreatedById = createdById;
        IsOpen = true;
        Revision = 1;
        Apply(mode, startsAt < now ? now : startsAt, endsAt, announcedFrom, endsAutomatically, messageUk, messageEn, now, longest);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceWindow"/> class for EF Core.
    /// </summary>
    private MaintenanceWindow()
    {
    }

    /// <summary>
    /// Gets what the window closes once it began.
    /// </summary>
    public MaintenanceMode Mode { get; private set; }

    /// <summary>
    /// Gets the planned start: the window begins then by itself.
    /// </summary>
    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>
    /// Gets the planned end: an estimate, unless <see cref="EndsAutomatically"/>.
    /// </summary>
    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>
    /// Gets since when the pages tell of the window.
    /// </summary>
    public DateTimeOffset AnnouncedFrom { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window ends by itself at <see cref="EndsAt"/>.
    /// </summary>
    public bool EndsAutomatically { get; private set; }

    /// <summary>
    /// Gets what the people are told, in Ukrainian. Public: whoever opens the site reads it.
    /// </summary>
    public string? MessageUk { get; private set; }

    /// <summary>
    /// Gets what the people are told, in English.
    /// </summary>
    public string? MessageEn { get; private set; }

    /// <summary>
    /// Gets when it was planned.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the administrator who planned it; nobody for the operator.
    /// </summary>
    public Guid? CreatedById { get; private set; }

    /// <summary>
    /// Gets when its start was written into the audit trail, once.
    /// </summary>
    public DateTimeOffset? StartNotedAt { get; private set; }

    /// <summary>
    /// Gets when it ended; nothing while it is open.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// Gets the administrator who ended it; nobody for the operator and the clock.
    /// </summary>
    public Guid? EndedById { get; private set; }

    /// <summary>
    /// Gets how it ended; nothing while it is open.
    /// </summary>
    public MaintenanceOutcome? Outcome { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window has not ended: a unique index lets one such row exist.
    /// </summary>
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Gets the number of the window's state, raised by every change: a change names the one it was made from.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Tells whether the window has begun at a moment.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> from the planned start on.</returns>
    public bool HasBegunAt(DateTimeOffset now) => now >= StartsAt;

    /// <summary>
    /// Tells whether an open window that ends as planned is over at a moment, though no row says so yet.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> when the clock ended it.</returns>
    public bool HasLapsedAt(DateTimeOffset now) => IsOpen && EndsAutomatically && now >= EndsAt;

    /// <summary>
    /// Tells whether the window outlasts its planned end at a moment.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> while it goes on after the planned end.</returns>
    public bool IsOverrunAt(DateTimeOffset now) => IsOpen && !EndsAutomatically && now >= EndsAt;

    /// <summary>
    /// Works out where the cabinet stands at a moment because of this window.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The phase.</returns>
    public MaintenancePhase PhaseAt(DateTimeOffset now)
    {
        if (!IsOpen || HasLapsedAt(now) || now < AnnouncedFrom)
        {
            return MaintenancePhase.None;
        }

        if (!HasBegunAt(now))
        {
            return MaintenancePhase.Announced;
        }

        return Mode == MaintenanceMode.Full ? MaintenancePhase.Full : MaintenancePhase.ReadOnly;
    }

    /// <summary>
    /// Changes an open window. Once it has begun its start and its announcement stand: only the mode, the planned end,
    /// the way it ends and the messages change.
    /// </summary>
    /// <param name="mode">What it closes.</param>
    /// <param name="startsAt">The planned start.</param>
    /// <param name="endsAt">The planned end.</param>
    /// <param name="announcedFrom">Since when the pages tell of it.</param>
    /// <param name="endsAutomatically">Whether it ends by itself at the planned end.</param>
    /// <param name="messageUk">What the people are told, in Ukrainian.</param>
    /// <param name="messageEn">The same in English.</param>
    /// <param name="now">The moment.</param>
    /// <param name="longest">The longest window the settings allow.</param>
    public void Change(
        MaintenanceMode mode,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset announcedFrom,
        bool endsAutomatically,
        string? messageUk,
        string? messageEn,
        DateTimeOffset now,
        TimeSpan longest)
    {
        EnsureOpen(now);
        var begun = HasBegunAt(now);
        Apply(
            mode,
            begun ? StartsAt : (startsAt < now ? now : startsAt),
            endsAt,
            begun ? AnnouncedFrom : announcedFrom,
            endsAutomatically,
            messageUk,
            messageEn,
            now,
            longest);
        Revision++;
    }

    /// <summary>
    /// Moves the planned end of an open window (the operator's command).
    /// </summary>
    /// <param name="endsAt">The new planned end.</param>
    /// <param name="now">The moment.</param>
    /// <param name="longest">The longest window the settings allow.</param>
    public void MoveEnd(DateTimeOffset endsAt, DateTimeOffset now, TimeSpan longest)
        => Change(Mode, StartsAt, endsAt, AnnouncedFrom, EndsAutomatically, MessageUk, MessageEn, now, longest);

    /// <summary>
    /// Marks the start as written into the audit trail.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> the first time, for a window that has begun.</returns>
    public bool NoteStart(DateTimeOffset now)
    {
        if (StartNotedAt is not null || !HasBegunAt(now))
        {
            return false;
        }

        StartNotedAt = now;
        return true;
    }

    /// <summary>
    /// Ends the window now: completed when it had begun, cancelled otherwise.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="endedById">The administrator who ended it; nobody for the operator.</param>
    /// <returns>How it ended.</returns>
    public MaintenanceOutcome End(DateTimeOffset now, Guid? endedById)
    {
        if (!IsOpen)
        {
            throw new DomainException(Texts.T("Це обслуговування вже завершено."));
        }

        var outcome = HasBegunAt(now) ? MaintenanceOutcome.Completed : MaintenanceOutcome.Cancelled;
        Close(HasLapsedAt(now) ? EndsAt : now, outcome, endedById);
        return outcome;
    }

    /// <summary>
    /// Writes down the end of a window the clock ended (<see cref="HasLapsedAt"/>).
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> when the window was closed by this call.</returns>
    public bool Settle(DateTimeOffset now)
    {
        if (!HasLapsedAt(now))
        {
            return false;
        }

        Close(EndsAt, MaintenanceOutcome.Completed, endedById: null);
        return true;
    }

    /// <summary>
    /// Closes the window.
    /// </summary>
    /// <param name="at">When it ended.</param>
    /// <param name="outcome">How it ended.</param>
    /// <param name="endedById">Who ended it.</param>
    private void Close(DateTimeOffset at, MaintenanceOutcome outcome, Guid? endedById)
    {
        EndedAt = at;
        Outcome = outcome;
        EndedById = endedById;
        IsOpen = false;
        Revision++;
    }

    /// <summary>
    /// Refuses a change of a window that is over.
    /// </summary>
    /// <param name="now">The moment.</param>
    private void EnsureOpen(DateTimeOffset now)
    {
        if (!IsOpen || HasLapsedAt(now))
        {
            throw new DomainException(Texts.T("Це обслуговування вже завершено."));
        }
    }

    /// <summary>
    /// Checks and sets what a window says.
    /// </summary>
    /// <param name="mode">What it closes.</param>
    /// <param name="startsAt">The planned start.</param>
    /// <param name="endsAt">The planned end.</param>
    /// <param name="announcedFrom">Since when the pages tell of it.</param>
    /// <param name="endsAutomatically">Whether it ends by itself at the planned end.</param>
    /// <param name="messageUk">What the people are told, in Ukrainian.</param>
    /// <param name="messageEn">The same in English.</param>
    /// <param name="now">The moment.</param>
    /// <param name="longest">The longest window the settings allow.</param>
    private void Apply(
        MaintenanceMode mode,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset announcedFrom,
        bool endsAutomatically,
        string? messageUk,
        string? messageEn,
        DateTimeOffset now,
        TimeSpan longest)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new DomainException(Texts.T("Невідомий режим обслуговування."));
        }

        if (endsAt <= startsAt)
        {
            throw new DomainException(Texts.T("Плановий кінець обслуговування має бути пізніше за початок."));
        }

        if (endsAt <= now)
        {
            throw new DomainException(Texts.T("Плановий кінець обслуговування має бути в майбутньому."));
        }

        if (endsAt - startsAt > longest)
        {
            throw new DomainException(Texts.T("Обслуговування не може тривати довше, ніж {0} год.", (int)longest.TotalHours));
        }

        Mode = mode;
        StartsAt = startsAt;
        EndsAt = endsAt;
        AnnouncedFrom = announcedFrom > startsAt ? startsAt : announcedFrom;
        EndsAutomatically = endsAutomatically;
        MessageUk = Guard.OptionalText(messageUk, MessageMaxLength, "Повідомлення українською");
        MessageEn = Guard.OptionalText(messageEn, MessageMaxLength, "Повідомлення англійською");
    }
}
