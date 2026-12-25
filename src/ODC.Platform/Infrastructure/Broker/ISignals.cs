namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// Wake-up signals between the processes of the cabinet. A signal is only a hint: it may be lost, repeated or forged, so
/// whoever receives one reads the database again and decides nothing by the signal itself, and every piece of work keeps
/// its own periodic round. Without a broker nothing is sent and nothing is received.
/// </summary>
public interface ISignals
{
    /// <summary>
    /// Tells the other processes that something happened. Call it after the change was committed: it never waits, never
    /// throws because of the broker, and the subscribers of this very process are not told (they already know).
    /// </summary>
    /// <param name="name">One of <see cref="SignalNames"/>.</param>
    /// <param name="ids">The identifiers it is about, if any.</param>
    void Publish(string name, params Guid[] ids);

    /// <summary>
    /// Calls a handler for every signal of a name another process sent. The handler must return at once and must not
    /// publish the same signal again.
    /// </summary>
    /// <param name="name">One of <see cref="SignalNames"/>.</param>
    /// <param name="handler">The handler, given the identifiers of the signal.</param>
    /// <returns>The subscription; disposing of it ends it.</returns>
    IDisposable Subscribe(string name, Action<IReadOnlyList<Guid>> handler);
}
