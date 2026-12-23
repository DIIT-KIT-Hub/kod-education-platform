using System.Text.Json;
using System.Text.Json.Serialization;

namespace ODC.Platform.Shared.Auditing;

/// <summary>
/// Writes the state of a recorded change by its name and reads it back. A name this version does not know (a record of a
/// newer one) reads as <see cref="AuditChangeState.Modified"/>: a trail lives for years, and one word must not make the
/// rest of its record unreadable, as <see cref="JsonStringEnumConverter"/> would.
/// </summary>
internal sealed class AuditChangeStateConverter : JsonConverter<AuditChangeState>
{
    /// <inheritdoc />
    public override AuditChangeState Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => Enum.TryParse<AuditChangeState>(reader.GetString(), out var state) && Enum.IsDefined(state) ? state : AuditChangeState.Modified;

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, AuditChangeState value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
