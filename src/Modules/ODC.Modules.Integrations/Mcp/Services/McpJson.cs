using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The JSON of the protocol: read strictly, written compactly.
/// </summary>
internal static class McpJson
{
    /// <summary>The JSON-RPC code of a text that is no JSON.</summary>
    public const int ParseError = -32700;

    /// <summary>The JSON-RPC code of a message that breaks the protocol.</summary>
    public const int InvalidRequest = -32600;

    /// <summary>The JSON-RPC code of an unknown method.</summary>
    public const int MethodNotFound = -32601;

    /// <summary>The JSON-RPC code of parameters a method does not take.</summary>
    public const int InvalidParams = -32602;

    /// <summary>
    /// How a message is read: no name twice (two readers could take different values), and no deep nesting.
    /// </summary>
    private static readonly JsonDocumentOptions Reading = new() { AllowDuplicateProperties = false, MaxDepth = 32 };

    /// <summary>
    /// How an answer is written: nothing empty, letters of every script as they are.
    /// </summary>
    private static readonly JsonSerializerOptions Writing = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>
    /// Reads a message.
    /// </summary>
    /// <param name="text">The body of the request.</param>
    /// <param name="message">The JSON.</param>
    /// <returns>Whether it is JSON whose every text can be read and stored (no half of a surrogate pair, no U+0000).</returns>
    public static bool TryParse(ReadOnlySpan<byte> text, out JsonElement message)
    {
        message = default;
        try
        {
            var read = JsonElement.Parse(text, Reading);
            if (!IsReadable(read))
            {
                return false;
            }

            message = read;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Turns what a tool read into JSON.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The object.</returns>
    public static JsonObject ToObject<T>(T value) => JsonSerializer.SerializeToNode(value, Writing)!.AsObject();

    /// <summary>
    /// Writes JSON as a text.
    /// </summary>
    /// <param name="node">The JSON.</param>
    /// <returns>The text without spaces.</returns>
    public static string ToText(JsonNode node) => node.ToJsonString(Writing);

    /// <summary>
    /// Writes JSON as the body of an answer.
    /// </summary>
    /// <param name="node">The JSON.</param>
    /// <returns>UTF-8.</returns>
    public static byte[] ToBytes(JsonNode node) => JsonSerializer.SerializeToUtf8Bytes(node, Writing);

    /// <summary>
    /// The answer to a request.
    /// </summary>
    /// <param name="id">The identifier of the request.</param>
    /// <param name="result">The result.</param>
    /// <returns>The message.</returns>
    public static JsonObject Result(JsonNode? id, JsonObject result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    /// <summary>
    /// The refusal of a message.
    /// </summary>
    /// <param name="id">The identifier of the request, or <see langword="null"/> when it could not be read.</param>
    /// <param name="code">The code.</param>
    /// <param name="message">What is wrong, for the developer of the client.</param>
    /// <returns>The error message.</returns>
    public static JsonObject Error(JsonNode? id, int code, string message)
        => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };

    /// <summary>
    /// Whether every text of a value can be read. The parser takes escapes it cannot turn into characters and fails only when
    /// the text is asked for.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The result.</returns>
    private static bool IsReadable(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => !value.GetString()!.Contains('\0', StringComparison.Ordinal),
        JsonValueKind.Array => value.EnumerateArray().All(IsReadable),
        JsonValueKind.Object => value.EnumerateObject().All(static p => !p.Name.Contains('\0', StringComparison.Ordinal) && IsReadable(p.Value)),
        _ => true,
    };
}
