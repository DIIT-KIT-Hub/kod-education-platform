namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The kinds of messages a client of the protocol sends.
/// </summary>
internal enum McpMessageKind
{
    /// <summary>It breaks JSON-RPC.</summary>
    Invalid = 0,

    /// <summary>A request: it has an identifier and gets an answer.</summary>
    Request = 1,

    /// <summary>A notification or an answer of the client: it gets none.</summary>
    Silent = 2,
}
