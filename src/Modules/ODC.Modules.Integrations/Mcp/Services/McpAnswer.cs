using System.Text.Json.Nodes;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// What the MCP address answers.
/// </summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The JSON-RPC message or messages, or <see langword="null"/> when nothing is to be answered.</param>
internal sealed record McpAnswer(int Status, JsonNode? Body);
