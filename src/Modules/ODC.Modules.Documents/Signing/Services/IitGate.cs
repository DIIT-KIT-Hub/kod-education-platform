using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Lets one caller at a time use the IIT library (it keeps global state), the signatures of documents first: a caller
/// of <see cref="NationalSignaturePriority.Low"/> (the file signing tool) enters only while no caller of
/// <see cref="NationalSignaturePriority.High"/> waits, so however many signatures the tool sends, a signer of a
/// document waits at most for the one step that holds the library now (review R3-T03, R3-N03). Every caller gives up
/// after its wait.
/// </summary>
internal sealed class IitGate
{
    /// <summary>
    /// Guards the state and wakes the waiting callers (<see cref="Monitor.Wait(object, TimeSpan)"/> needs an object).
    /// </summary>
    private readonly object _sync = new();

    /// <summary>
    /// Whether a caller holds the library.
    /// </summary>
    private bool _held;

    /// <summary>
    /// How many callers of <see cref="NationalSignaturePriority.High"/> wait.
    /// </summary>
    private int _waitingHigh;

    /// <summary>
    /// Gets how many callers of <see cref="NationalSignaturePriority.High"/> wait now (for the tests).
    /// </summary>
    internal int WaitingHigh
    {
        get
        {
            lock (_sync)
            {
                return _waitingHigh;
            }
        }
    }

    /// <summary>
    /// Takes the library, waiting at most <paramref name="wait"/>.
    /// </summary>
    /// <param name="priority">Whose turn it is.</param>
    /// <param name="wait">How long to wait.</param>
    /// <returns>Whether the library was taken (then <see cref="Exit"/> must follow).</returns>
    public bool TryEnter(NationalSignaturePriority priority, TimeSpan wait)
    {
        var high = priority == NationalSignaturePriority.High;
        var deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        lock (_sync)
        {
            if (high)
            {
                _waitingHigh++;
            }

            try
            {
                while (_held || (!high && _waitingHigh > 0))
                {
                    var left = deadline - Environment.TickCount64;
                    if (left <= 0)
                    {
                        return false;
                    }

                    Monitor.Wait(_sync, TimeSpan.FromMilliseconds(left));
                }

                _held = true;
                return true;
            }
            finally
            {
                if (high)
                {
                    _waitingHigh--;

                    // A caller of low priority that waited behind this one may go once nobody of high priority waits.
                    Monitor.PulseAll(_sync);
                }
            }
        }
    }

    /// <summary>
    /// Gives the library back and wakes the waiting callers.
    /// </summary>
    public void Exit()
    {
        lock (_sync)
        {
            _held = false;
            Monitor.PulseAll(_sync);
        }
    }
}
