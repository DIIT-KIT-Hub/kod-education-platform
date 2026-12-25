using System.Text.Json;
using System.Text.Json.Nodes;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// A JSON-RPC 2.0 message as it was read.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Id">The identifier of a request, repeated in its answer.</param>
/// <param name="Method">The method of a request.</param>
/// <param name="Params">The parameters, if any.</param>
internal sealed record McpMessage(McpMessageKind Kind, JsonNode? Id = null, string Method = "", JsonElement? Params = null)
{
    /// <summary>
    /// Reads a message.
    /// </summary>
    /// <param name="message">The JSON.</param>
    /// <returns>The message; one that breaks the protocol is <see cref="McpMessageKind.Invalid"/>.</returns>
    public static McpMessage Read(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("jsonrpc", out var version) || version.ValueKind != JsonValueKind.String || !version.ValueEquals("2.0"))
        {
            return new McpMessage(McpMessageKind.Invalid);
        }

        JsonNode? id = null;
        var hasId = message.TryGetProperty("id", out var identifier);
        if (hasId)
        {
            if (identifier.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
            {
                return new McpMessage(McpMessageKind.Invalid);
            }

            id = JsonValue.Create(identifier);
        }

        if (!message.TryGetProperty("method", out var method))
        {
            // The server asks nothing, so an answer of the client answers nothing: it is taken and left at that.
            var isAnswer = message.TryGetProperty("result", out _) || message.TryGetProperty("error", out _);
            return isAnswer ? new McpMessage(McpMessageKind.Silent) : new McpMessage(McpMessageKind.Invalid, id);
        }

        if (method.ValueKind != JsonValueKind.String)
        {
            return new McpMessage(McpMessageKind.Invalid, id);
        }

        JsonElement? parameters = message.TryGetProperty("params", out var given) ? given : null;
        return new McpMessage(hasId ? McpMessageKind.Request : McpMessageKind.Silent, id, method.GetString()!, parameters);
    }
}
