using System.Text.Json;
using System.Text.Json.Serialization;

namespace ODC.Platform.Shared.Auditing;

/// <summary>
/// One entity's change in the record of an audit entry: the entity, its key, what happened to it and the entity before
/// and after the save (every recorded property; <see cref="Changed"/> names the ones whose value changed).
/// </summary>
/// <param name="Entity">The entity (its class; "Owner.Class" for an owned one).</param>
/// <param name="Key">The key values, joined by "/".</param>
/// <param name="State">What happened to it.</param>
/// <param name="Before">The entity before the save (null for an added entity).</param>
/// <param name="After">The entity after the save (null for a removed entity).</param>
/// <param name="Changed">The properties whose value changed (a changed entity only).</param>
public sealed record AuditChange(
    string Entity,
    string? Key,
    AuditChangeState State,
    IReadOnlyDictionary<string, string?>? Before,
    IReadOnlyDictionary<string, string?>? After,
    IReadOnlyList<string>? Changed)
{
    /// <summary>
    /// How a record is written and read: camel-case names, nulls kept (a value that became null is a change), the state by
    /// its name.
    /// </summary>
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new AuditChangeStateConverter() },
    };

    /// <summary>
    /// Reads the record of an audit entry.
    /// </summary>
    /// <param name="json">The record (<c>AuditEntry.Changes</c>).</param>
    /// <returns>The changes, empty for none or an unreadable record.</returns>
    public static IReadOnlyList<AuditChange> ReadAll(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<AuditChange>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
