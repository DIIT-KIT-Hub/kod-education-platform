using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Lets the anonymous requests hash at most as many passwords at once as the server has processors (audit RATE-09): a hash is
/// slow on purpose, so a flood of sign-ins would take every thread from everybody else. A request that gets no turn within
/// <see cref="Wait"/> answers 503 <see cref="BusyCode"/>. It takes its turn before anything about the account shows — whether
/// it exists, is blocked, waits for its activation — so the answer and the wait are the same for every address.
/// </summary>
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
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _turns;

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordLane"/> class with a turn per processor.
    /// </summary>
    public PasswordLane()
        : this(Environment.ProcessorCount)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordLane"/> class.
    /// </summary>
    /// <param name="turns">The passwords hashed at once.</param>
    internal PasswordLane(int turns)
        => _turns = new SemaphoreSlim(turns, turns);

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

    /// <inheritdoc />
    public void Dispose() => _turns.Dispose();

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
