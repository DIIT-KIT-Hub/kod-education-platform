namespace ODC.Platform.Shared.Text;

/// <summary>
/// The pattern of a search by a part of a text: <c>EF.Functions.ILike(column, SearchPattern.Containing(term), SearchPattern.Escape)</c>.
/// The term is matched literally (its <c>%</c>, <c>_</c> and <c>\</c> are escaped with <see cref="Escape"/>, which every
/// search names: the provider writes <c>ESCAPE ''</c> for a pattern without one, and the backslashes would then be
/// looked for as they are, so a term with a percent sign found nothing) and regardless of case, and a column with a
/// trigram index (<c>gin_trgm_ops</c> of <c>pg_trgm</c>) is searched through the index instead of read whole.
/// </summary>
public static class SearchPattern
{
    /// <summary>
    /// The most words of one search that are looked for: each adds a condition to the query.
    /// </summary>
    public const int MaxWords = 10;

    /// <summary>
    /// The character the patterns escape with, to pass with every pattern.
    /// </summary>
    public const string Escape = "\\";

    /// <summary>
    /// The words of a search for a person, each of which must match a part of their name or address, so a last and a first
    /// name typed together find the person in either order.
    /// </summary>
    /// <param name="term">The typed term.</param>
    /// <returns>The words, at most <see cref="MaxWords"/>.</returns>
    public static IReadOnlyList<string> WordsOf(string term)
    {
        ArgumentNullException.ThrowIfNull(term);
        return [.. term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(MaxWords)];
    }

    /// <summary>
    /// The pattern of the texts that contain <paramref name="term"/>.
    /// </summary>
    /// <param name="term">The typed term.</param>
    /// <returns>The pattern for <c>ILIKE</c> (escape character <c>\</c>, PostgreSQL's default).</returns>
    public static string Containing(string term)
    {
        ArgumentNullException.ThrowIfNull(term);
        var escaped = term
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }
}
