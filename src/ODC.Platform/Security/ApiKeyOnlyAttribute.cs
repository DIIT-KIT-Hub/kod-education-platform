namespace ODC.Platform.Security;

/// <summary>
/// Marks an endpoint made for programs: it is authenticated by an API key alone, and the key must have been given one scope by
/// name. The cookies of such a request are not read or renewed, so a page that sends the person's browser here gets the
/// answer of a stranger.
/// </summary>
/// <param name="scope">The scope the key must have.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ApiKeyOnlyAttribute(string scope) : Attribute
{
    /// <summary>
    /// Gets the scope the key must have.
    /// </summary>
    public string Scope { get; } = scope;
}
