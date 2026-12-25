namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The versions of a person as weak entity tags (RFC 7644, §3.14).
/// </summary>
internal static class ScimVersions
{
    /// <summary>
    /// The entity tag of a version.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns>The tag.</returns>
    public static string Tag(string version) => $"W/\"{version}\"";

    /// <summary>
    /// Whether a condition of a request names a version: weakly, since every tag of the cabinet is weak.
    /// </summary>
    /// <param name="condition">The header, or <see langword="null"/> without one.</param>
    /// <param name="version">The version.</param>
    /// <returns><see langword="true"/> also for <c>*</c>.</returns>
    public static bool Match(string? condition, string version)
        => condition is not null
            && condition.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Any(tag => tag == "*" || Bare(tag) == $"\"{version}\"");

    /// <summary>
    /// A tag without the mark of a weak one.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The quoted text.</returns>
    private static string Bare(string tag) => tag.StartsWith("W/", StringComparison.Ordinal) ? tag[2..] : tag;
}
