using ODC.Platform.Shared.Signatures;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Lets one caller at a time use the IIT library (it keeps global state), the signatures of documents first: a caller
/// of <see cref="NationalSignaturePriority.Low"/> (the file signing tool) enters only while no caller of
/// <see cref="NationalSignaturePriority.High"/> waits, so however many signatures the tool sends, a signer of a
/// document waits at most for the one step that holds the library now (review R3-T03, R3-N03). Callers of one priority
/// enter in the order they came; every caller gives up after its wait, and waits without holding a thread.
/// </summary>
internal sealed class IitGate
{
    /// <summary>
    /// Guards the state.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// The waiting callers of <see cref="NationalSignaturePriority.High"/>, the earliest first.
    /// </summary>
    private readonly LinkedList<TaskCompletionSource<bool>> _high = [];

    /// <summary>
    /// The waiting callers of <see cref="NationalSignaturePriority.Low"/>, the earliest first.
    /// </summary>
    private readonly LinkedList<TaskCompletionSource<bool>> _low = [];

    /// <summary>
    /// Whether a caller holds the library.
    /// </summary>
    private bool _held;

    /// <summary>
    /// Gets how many callers of <see cref="NationalSignaturePriority.High"/> wait now (for the tests).
    /// </summary>
    internal int WaitingHigh
    {
        get
        {
            lock (_sync)
            {
                return _high.Count;
            }
        }
    }

    /// <summary>
    /// Takes the library, waiting at most <paramref name="wait"/>.
    /// </summary>
    /// <param name="priority">Whose turn it is.</param>
    /// <param name="wait">How long to wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the library was taken (then <see cref="Exit"/> must follow).</returns>
    public async Task<bool> TryEnterAsync(NationalSignaturePriority priority, TimeSpan wait, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var queue = priority == NationalSignaturePriority.High ? _high : _low;
        var turn = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            // Whoever gives the library back hands it to a waiting caller, so a free library has no queue.
            if (!_held)
            {
                _held = true;
                return true;
            }

            queue.AddLast(turn);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(wait);
        await using var gaveUp = limit.Token.Register(() => turn.TrySetResult(false));
        if (await turn.Task)
        {
            return true;
        }

        lock (_sync)
        {
            queue.Remove(turn);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    /// <summary>
    /// Gives the library back: to the earliest waiting caller of high priority, else of low priority, else to nobody.
    /// </summary>
    public void Exit()
    {
        lock (_sync)
        {
            foreach (var queue in new[] { _high, _low })
            {
                while (queue.First is { } next)
                {
                    queue.RemoveFirst();

                    // One that gave up in this very moment is passed over.
                    if (next.Value.TrySetResult(true))
                    {
                        return;
                    }
                }
            }

            _held = false;
        }
    }
}
