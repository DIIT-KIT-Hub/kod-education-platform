using System.Text.Json;
using System.Text.Json.Serialization;

namespace ODC.Channels.Core.Protocol;

/// <summary>
/// How both sides of the gateway write and read JSON: names in camel case, enums by their names, nothing twice and nothing
/// missing.
/// </summary>
public static class GatewayJson
{
    /// <summary>
    /// The media type of every body.
    /// </summary>
    public const string ContentType = "application/json";

    /// <summary>
    /// Gets the settings of the serializer.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 8,
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };
}
