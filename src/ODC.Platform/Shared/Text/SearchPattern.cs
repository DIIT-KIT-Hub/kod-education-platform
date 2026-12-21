namespace ODC.Platform.Shared.Text;

/// <summary>
/// The pattern of a search by a part of a text: <c>EF.Functions.ILike(column, SearchPattern.Containing(term))</c>. The
/// term is matched literally (its <c>%</c>, <c>_</c> and <c>\</c> are escaped) and regardless of case, and a column with a
/// trigram index (<c>gin_trgm_ops</c> of <c>pg_trgm</c>) is searched through the index instead of read whole.
/// </summary>
public static class SearchPattern
{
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
