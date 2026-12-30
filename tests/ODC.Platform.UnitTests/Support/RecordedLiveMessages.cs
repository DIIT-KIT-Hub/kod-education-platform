using ODC.Platform.Shared.Realtime;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The live messages the browsers would get.
/// </summary>
internal sealed class RecordedLiveMessages : ILiveMessages
{
    /// <summary>
    /// Gets the messages in their order.
    /// </summary>
    public List<(IReadOnlyCollection<Guid> Users, string Method, IReadOnlyList<object?> Arguments)> Sent { get; } = [];

    /// <inheritdoc/>
    public void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments) => Sent.Add((users, method, arguments));

    /// <inheritdoc/>
    public void SendToEveryone(string method, params object?[] arguments) => Sent.Add(([], method, arguments));
}
