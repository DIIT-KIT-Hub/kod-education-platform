using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Lets the anonymous requests hash at most as many passwords at once as the server has processors (audit RATE-09): a hash is
/// slow on purpose, so a flood of sign-ins would take every thread from everybody else. A request that gets no turn within
/// <see cref="Wait"/> answers 503 <see cref="BusyCode"/>. It takes its turn before anything about the account shows — whether
/// it exists, is blocked, waits for its activation — so the answer and the wait are the same for every address.
/// </summary>
/// <remarks>
/// A part of the turns (<see cref="ReservedOf"/>) is kept for the browsers an account already signed in on
/// (<see cref="KnownDevices"/>): strangers who fill the others make no owner wait on their own computer (review R1-C06). A
/// stranger's browser cannot tell: only the browser that holds the cookie of an account gets such a turn, and only while its
/// device has guesses left. What a signed-in person does — the change of the password — takes no turn at all.
/// </remarks>
public sealed class PasswordLane : IDisposable
{
    /// <summary>
    /// The error code of a request that got no turn.
    /// </summary>
    public const string BusyCode = "server_busy";

    /// <summary>
    /// The longest wait for a turn.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The turns anybody takes.
    /// </summary>
    private readonly SemaphoreSlim _turns;

    /// <summary>
    /// The turns of the known devices.
    /// </summary>
    private readonly SemaphoreSlim _reserved;

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordLane"/> class with a turn per processor, a part of them for the
    /// known devices. A server with one processor has one turn of each kind.
    /// </summary>
    public PasswordLane()
        : this(Math.Max(1, Environment.ProcessorCount - ReservedOf(Environment.ProcessorCount)), ReservedOf(Environment.ProcessorCount))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordLane"/> class.
    /// </summary>
    /// <param name="turns">The passwords hashed at once for anybody.</param>
    /// <param name="reserved">Those hashed at once for the known devices besides.</param>
    internal PasswordLane(int turns, int reserved = 1)
    {
        _turns = new SemaphoreSlim(turns, turns);
        _reserved = new SemaphoreSlim(reserved, reserved);
    }

    /// <summary>
    /// The answer to a request that got no turn.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new(BusyCode, Texts.T("Сервер зараз обробляє багато запитів. Спробуйте ще раз за кілька секунд."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(5) };

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The turn, given back when it is disposed, or <see langword="null"/> when none came free in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
        => await _turns.WaitAsync(Wait, cancellationToken) ? new Turn(_turns) : null;

    /// <summary>
    /// Waits for a turn of a known device: one that is free among anybody's, else one of those kept for such devices.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The turn, given back when it is disposed, or <see langword="null"/> when none came free in time.</returns>
    public async Task<IDisposable?> EnterKnownAsync(CancellationToken cancellationToken)
    {
        if (await _turns.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return new Turn(_turns);
        }

        return await _reserved.WaitAsync(Wait, cancellationToken) ? new Turn(_reserved) : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _turns.Dispose();
        _reserved.Dispose();
    }

    /// <summary>
    /// How many of a server's turns are kept for the known devices: a quarter, and one at least.
    /// </summary>
    /// <param name="processors">The processors.</param>
    /// <returns>The turns.</returns>
    internal static int ReservedOf(int processors) => Math.Max(1, processors / 4);

    /// <summary>
    /// A turn.
    /// </summary>
    /// <param name="turns">The turns it goes back to.</param>
    private sealed class Turn(SemaphoreSlim turns) : IDisposable
    {
        /// <summary>
        /// Whether the turn was given back.
        /// </summary>
        private bool _returned;

        /// <inheritdoc />
        public void Dispose()
        {
            if (!_returned)
            {
                _returned = true;
                turns.Release();
            }
        }
    }
}
