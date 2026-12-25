namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// A pointer to messages of an outbox: where they are, never what they say. The worker that gets one reads the rows from
/// the database with its own rights, so a pointer nobody of the cabinet wrote makes it read rows it would deliver anyway.
/// </summary>
/// <param name="Database">The organization whose database holds the messages, or <see langword="null"/> for the master.</param>
/// <param name="Batch">The batch of the messages (<c>OutboxMessage.Batch</c>).</param>
/// <param name="Messages">The messages, at most <see cref="MaxMessages"/>.</param>
internal sealed record OutboxPointer(Guid? Database, Guid Batch, IReadOnlyList<Guid> Messages)
{
    /// <summary>
    /// The most messages one pointer names; a request that wrote more sends several.
    /// </summary>
    public const int MaxMessages = 200;

    /// <summary>
    /// The largest pointer that is read, in bytes.
    /// </summary>
    public const int MaxBytes = 32 * 1024;

    /// <summary>
    /// What the master database is called in a pointer.
    /// </summary>
    private const string Master = "master";

    /// <summary>
    /// Reads a pointer.
    /// </summary>
    /// <param name="body">The body of the message.</param>
    /// <returns>The pointer, or <see langword="null"/> when the body is none.</returns>
    public static OutboxPointer? Read(ReadOnlyMemory<byte> body)
    {
        using var document = BrokerJson.Open(body, MaxBytes);
        if (document is null)
        {
            return null;
        }

        var message = document.RootElement;
        if (!Guid.TryParseExact(BrokerJson.Text(message, "batch"), "D", out var batch)
            || BrokerJson.Ids(message, "messages", MaxMessages) is not { Count: > 0 } messages)
        {
            return null;
        }

        var database = BrokerJson.Text(message, "database");
        if (database == Master)
        {
            return new OutboxPointer(null, batch, messages);
        }

        // The empty identifier is the master's key in the schedule: no organization has it.
        if (Guid.TryParseExact(database, "D", out var organization) && organization != Guid.Empty)
        {
            return new OutboxPointer(organization, batch, messages);
        }

        return null;
    }

    /// <summary>
    /// Writes the pointer as the body of a message.
    /// </summary>
    /// <returns>The body.</returns>
    public byte[] ToBody() => BrokerJson.Write(writer =>
    {
        writer.WriteString("database", Database?.ToString("D") ?? Master);
        writer.WriteString("batch", Batch);
        BrokerJson.WriteIds(writer, "messages", Messages);
    });
}
