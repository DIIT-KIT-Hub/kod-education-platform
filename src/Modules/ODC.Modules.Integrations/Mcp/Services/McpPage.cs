namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// A page of a list as a tool answers it.
/// </summary>
/// <typeparam name="T">The rows.</typeparam>
/// <param name="Items">The rows of the page.</param>
/// <param name="Page">The page, from 1.</param>
/// <param name="PageSize">The most rows of a page.</param>
/// <param name="TotalCount">How many rows there are in all.</param>
internal sealed record McpPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
