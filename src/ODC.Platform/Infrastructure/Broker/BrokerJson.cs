using System.Buffers;
using System.Text.Json;

namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// The strict reading of the broker's small messages: one JSON object of version 1 within a size, a list of identifiers
/// within a number; whatever else a message holds is refused, not repaired.
/// </summary>
internal static class BrokerJson
{
    /// <summary>
    /// The version of both messages.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// How a message is read: no comments, no trailing commas, nothing nested deeper than a list.
    /// </summary>
    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 4, AllowDuplicateProperties = false };

    /// <summary>
    /// Writes a message.
    /// </summary>
    /// <param name="write">Writes the properties after the version.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", Version);
            write(writer);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Writes a list of identifiers.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The property.</param>
    /// <param name="ids">The identifiers.</param>
    public static void WriteIds(Utf8JsonWriter writer, string name, IReadOnlyList<Guid> ids)
    {
        writer.WriteStartArray(name);
        foreach (var id in ids)
        {
            writer.WriteStringValue(id);
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// Opens a message.
    /// </summary>
    /// <param name="body">The bytes.</param>
    /// <param name="maxBytes">The most bytes it may have.</param>
    /// <returns>The document, or <see langword="null"/> when it is no object of the known version.</returns>
    public static JsonDocument? Open(ReadOnlyMemory<byte> body, int maxBytes)
    {
        if (body.IsEmpty || body.Length > maxBytes)
        {
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body, Strict);
        }
        catch (JsonException)
        {
            return null;
        }

        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("v", out var version)
            && version.ValueKind == JsonValueKind.Number
            && version.TryGetInt32(out var number)
            && number == Version)
        {
            return document;
        }

        document.Dispose();
        return null;
    }

    /// <summary>
    /// Reads a text property.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="name">The property.</param>
    /// <returns>The text, or <see langword="null"/> when it is missing or no text.</returns>
    public static string? Text(JsonElement message, string name)
    {
        if (!message.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            // Bytes that are no UTF-8, or half of a surrogate pair.
            return null;
        }
    }

    /// <summary>
    /// Reads a list of identifiers.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="name">The property.</param>
    /// <param name="max">The most identifiers it may have.</param>
    /// <returns>The different identifiers in their order, or <see langword="null"/> when it is no such list.</returns>
    public static IReadOnlyList<Guid>? Ids(JsonElement message, string name, int max)
    {
        if (!message.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > max)
        {
            return null;
        }

        var ids = new List<Guid>(list.GetArrayLength());
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !item.TryGetGuid(out var id))
            {
                return null;
            }

            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
