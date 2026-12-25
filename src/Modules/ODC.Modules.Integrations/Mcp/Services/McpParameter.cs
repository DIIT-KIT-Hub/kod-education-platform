using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// A parameter of a tool: the schema a client is shown and the check of what it sends come from the same words.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Kind">The kind of the value.</param>
/// <param name="Description">What it means, for the model.</param>
internal sealed record McpParameter(string Name, McpParameterKind Kind, string Description)
{
    /// <summary>
    /// The longest text.
    /// </summary>
    public const int MaxText = 200;

    /// <summary>
    /// Gets a value indicating whether the tool needs it.
    /// </summary>
    public bool IsRequired { get; init; }

    /// <summary>
    /// Gets the names of a <see cref="McpParameterKind.Choice"/>.
    /// </summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>
    /// Gets the largest <see cref="McpParameterKind.Number"/>; the smallest is 1.
    /// </summary>
    public int Maximum { get; init; } = int.MaxValue;

    /// <summary>
    /// Describes the parameter as a JSON Schema.
    /// </summary>
    /// <returns>The schema.</returns>
    public JsonObject ToSchema()
    {
        var schema = new JsonObject { ["type"] = Kind == McpParameterKind.Number ? "integer" : "string", ["description"] = Description };
        switch (Kind)
        {
            case McpParameterKind.Id:
                schema["format"] = "uuid";
                break;
            case McpParameterKind.Text:
                schema["minLength"] = 1;
                schema["maxLength"] = MaxText;
                break;
            case McpParameterKind.Choice:
                schema["enum"] = new JsonArray([.. Choices.Select(static c => JsonValue.Create(c))]);
                break;
            case McpParameterKind.Date:
                schema["format"] = "date";
                break;
            default:
                schema["minimum"] = 1;
                schema["maximum"] = Maximum;
                break;
        }

        return schema;
    }

    /// <summary>
    /// Reads a value.
    /// </summary>
    /// <param name="value">What the client sent.</param>
    /// <returns>The value (<see cref="Guid"/>, <see cref="string"/>, <see cref="DateOnly"/> or <see cref="int"/>), or
    /// <see langword="null"/> when the schema does not allow it.</returns>
    public object? Read(JsonElement value)
    {
        if (Kind == McpParameterKind.Number)
        {
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 1 && number <= Maximum ? number : null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()!;
        switch (Kind)
        {
            case McpParameterKind.Id:
                return Guid.TryParseExact(text, "D", out var id) ? id : null;
            case McpParameterKind.Date:
                return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
            case McpParameterKind.Choice:
                return Choices.Contains(text, StringComparer.Ordinal) ? text : null;
            default:
                return text.Length is > 0 and <= MaxText ? text : null;
        }
    }
}
