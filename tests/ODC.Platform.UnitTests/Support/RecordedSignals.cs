using ODC.Platform.Infrastructure.Broker;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The signals between the processes as a test sends and sees them: what is published here is heard by nobody, and what
/// another process would say is said by <see cref="Hear"/>.
/// </summary>
internal sealed class RecordedSignals : ISignals
{
    /// <summary>
    /// The handlers of the signals.
    /// </summary>
    private readonly List<(string Name, Action<IReadOnlyList<Guid>> Handler)> _handlers = [];

    /// <summary>
    /// Gets what was published.
    /// </summary>
    public List<(string Name, Guid[] Ids)> Published { get; } = [];

    /// <summary>
    /// Gets how many handlers listen.
    /// </summary>
    public int Listeners => _handlers.Count;

    /// <inheritdoc/>
    public void Publish(string name, params Guid[] ids) => Published.Add((name, ids));

    /// <inheritdoc/>
    public IDisposable Subscribe(string name, Action<IReadOnlyList<Guid>> handler)
    {
        var entry = (name, handler);
        _handlers.Add(entry);
        return new Subscription(() => _handlers.Remove(entry));
    }

    /// <summary>
    /// Tells the handlers of a signal of another process.
    /// </summary>
    /// <param name="name">The signal.</param>
    /// <param name="ids">What it is about.</param>
    public void Hear(string name, params Guid[] ids)
    {
        foreach (var (_, handler) in _handlers.Where(h => h.Name == name).ToList())
        {
            handler(ids);
        }
    }

    /// <summary>
    /// A handler that listens until it is disposed of.
    /// </summary>
    /// <param name="end">Takes the handler away.</param>
    private sealed class Subscription(Action end) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => end();
    }
}
