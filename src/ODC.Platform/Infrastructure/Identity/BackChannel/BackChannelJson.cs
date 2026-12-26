using System.Text.Json;
using System.Text.Json.Serialization;

namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// The JSON of the back channel, read strictly on both sides: every value of a contract must be there, a status is a name
/// and never a number, and no property comes twice. An empty object is therefore no answer, never a renewed sign-in.
/// </summary>
public static class BackChannelJson
{
    /// <summary>
    /// The media type of the messages.
    /// </summary>
    public const string MediaType = "application/json";

    /// <summary>
    /// The longest message either side reads.
    /// </summary>
    public const int MaxLength = 32 * 1024;

    /// <summary>
    /// Gets the rules.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 4,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };
}
