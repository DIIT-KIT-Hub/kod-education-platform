namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// A signal as it travels: its name and identifiers.
/// </summary>
/// <param name="Name">One of <see cref="SignalNames"/>.</param>
/// <param name="Ids">The identifiers it is about, at most <see cref="MaxIds"/>.</param>
internal sealed record SignalMessage(string Name, IReadOnlyList<Guid> Ids)
{
    /// <summary>
    /// The most identifiers of one signal.
    /// </summary>
    public const int MaxIds = 100;

    /// <summary>
    /// The largest signal that is read, in bytes.
    /// </summary>
    public const int MaxBytes = 8 * 1024;

    /// <summary>
    /// Reads a signal.
    /// </summary>
    /// <param name="body">The body of the message.</param>
    /// <returns>The signal, or <see langword="null"/> when the body is none or its name is unknown.</returns>
    public static SignalMessage? Read(ReadOnlyMemory<byte> body)
    {
        using var document = BrokerJson.Open(body, MaxBytes);
        if (document is null || BrokerJson.Text(document.RootElement, "name") is not { } name || !SignalNames.All.Contains(name))
        {
            return null;
        }

        return BrokerJson.Ids(document.RootElement, "ids", MaxIds) is { } ids ? new SignalMessage(name, ids) : null;
    }

    /// <summary>
    /// Writes the signal as the body of a message.
    /// </summary>
    /// <returns>The body.</returns>
    public byte[] ToBody() => BrokerJson.Write(writer =>
    {
        writer.WriteString("name", Name);
        BrokerJson.WriteIds(writer, "ids", Ids);
    });
}
