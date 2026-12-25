namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The kinds of values a tool takes.
/// </summary>
internal enum McpParameterKind
{
    /// <summary>An identifier (a UUID).</summary>
    Id = 0,

    /// <summary>A short text.</summary>
    Text = 1,

    /// <summary>One of the listed names.</summary>
    Choice = 2,

    /// <summary>A day, <c>yyyy-MM-dd</c>.</summary>
    Date = 3,

    /// <summary>A whole number within limits.</summary>
    Number = 4,
}
