using System.Text.Json.Nodes;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// A tool of the MCP server. Every one only reads.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Title">The title a client shows.</param>
/// <param name="Description">What it answers, for the model.</param>
/// <param name="Permission">The permission of what it reads: the key must have it as a scope.</param>
/// <param name="Parameters">What it takes.</param>
/// <param name="ReadAsync">Reads the answer.</param>
internal sealed record McpTool(
    string Name,
    string Title,
    string Description,
    string Permission,
    IReadOnlyList<McpParameter> Parameters,
    Func<McpArguments, CancellationToken, Task<Result<JsonObject>>> ReadAsync)
{
    /// <summary>
    /// Describes the tool to a client.
    /// </summary>
    /// <returns>The entry of <c>tools/list</c>.</returns>
    public JsonObject Describe()
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(Parameters.Select(static p => KeyValuePair.Create<string, JsonNode?>(p.Name, p.ToSchema()))),
            ["additionalProperties"] = false,
        };
        var needed = Parameters.Where(static p => p.IsRequired).Select(static p => JsonValue.Create(p.Name)).ToList();
        if (needed.Count > 0)
        {
            schema["required"] = new JsonArray([.. needed]);
        }

        return new JsonObject
        {
            ["name"] = Name,
            ["title"] = Title,
            ["description"] = Description,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject { ["title"] = Title, ["readOnlyHint"] = true, ["openWorldHint"] = false },
        };
    }
}
