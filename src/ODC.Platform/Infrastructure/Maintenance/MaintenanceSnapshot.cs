using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// What a process knows of the cabinet's maintenance: the open window as the master database held it at the last read,
/// or none. It never changes; the phase is worked out from it and the clock at every question, so a planned start and an
/// end by the clock need no message between the processes (ADR 0011).
/// </summary>
public sealed class MaintenanceSnapshot
{
    /// <summary>
    /// The open window, read without tracking and never changed here.
    /// </summary>
    private readonly MaintenanceWindow? _window;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceSnapshot"/> class.
    /// </summary>
    /// <param name="window">The open window, or none.</param>
    internal MaintenanceSnapshot(MaintenanceWindow? window) => _window = window is { IsOpen: true } ? window : null;

    /// <summary>
    /// Gets the snapshot of a cabinet without an open window.
    /// </summary>
    public static MaintenanceSnapshot None { get; } = new(null);

    /// <summary>
    /// Gets the identifier of the open window, if there is one.
    /// </summary>
    public Guid? WindowId => _window?.Id;

    /// <summary>
    /// Gets the number of the window's state.
    /// </summary>
    public int Revision => _window?.Revision ?? 0;

    /// <summary>
    /// Gets what the window closes.
    /// </summary>
    public MaintenanceMode Mode => _window?.Mode ?? MaintenanceMode.ReadOnly;

    /// <summary>
    /// Gets the planned start.
    /// </summary>
    public DateTimeOffset StartsAt => _window?.StartsAt ?? default;

    /// <summary>
    /// Gets the planned end.
    /// </summary>
    public DateTimeOffset EndsAt => _window?.EndsAt ?? default;

    /// <summary>
    /// Gets a value indicating whether the window ends by itself at the planned end.
    /// </summary>
    public bool EndsAutomatically => _window?.EndsAutomatically ?? false;

    /// <summary>
    /// Gets the message to the people in Ukrainian, if any.
    /// </summary>
    public string? MessageUk => _window?.MessageUk;

    /// <summary>
    /// Gets the message to the people in English, if any.
    /// </summary>
    public string? MessageEn => _window?.MessageEn;

    /// <summary>
    /// Works out where the cabinet stands at a moment.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns>The phase.</returns>
    public MaintenancePhase PhaseAt(DateTimeOffset now) => _window?.PhaseAt(now) ?? MaintenancePhase.None;

    /// <summary>
    /// Tells whether the window goes on after its planned end at a moment.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> while it does.</returns>
    public bool IsOverrunAt(DateTimeOffset now) => _window?.IsOverrunAt(now) ?? false;

    /// <summary>
    /// Tells whether the people may know of the window at a moment: it is announced and not over.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> when the pages show it.</returns>
    public bool IsPublicAt(DateTimeOffset now) => PhaseAt(now) != MaintenancePhase.None;

    /// <summary>
    /// Chooses the message of a language, falling back to the other one.
    /// </summary>
    /// <param name="english">Whether the reader's language is English.</param>
    /// <returns>The message, or nothing.</returns>
    public string? MessageIn(bool english) => english ? MessageEn ?? MessageUk : MessageUk ?? MessageEn;
}
