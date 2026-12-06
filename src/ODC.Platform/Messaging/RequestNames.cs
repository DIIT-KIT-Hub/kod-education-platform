namespace ODC.Platform.Messaging;

/// <summary>
/// Short, readable names of request types for logs: <c>SubmitTicketCommand</c> instead of the full type name (every
/// request is a top-level type of its use case folder, so the name alone is unique).
/// </summary>
internal static class RequestNames
{
    /// <summary>
    /// Returns the short name of a request type.
    /// </summary>
    /// <param name="type">The request type.</param>
    /// <returns>The name.</returns>
    public static string Of(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.Name;
    }
}
