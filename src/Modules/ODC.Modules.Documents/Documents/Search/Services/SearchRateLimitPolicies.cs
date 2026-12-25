namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The names of the rate limit policies of the full-text search.
/// </summary>
internal static class SearchRateLimitPolicies
{
    /// <summary>
    /// Searches in the texts of documents, per person: as many as other expensive reads (a list without one is not counted).
    /// </summary>
    public const string ContentSearch = "document-content-search";

    /// <summary>
    /// Requests to make the index anew, per person.
    /// </summary>
    public const string Rebuild = "document-search-rebuild";
}
