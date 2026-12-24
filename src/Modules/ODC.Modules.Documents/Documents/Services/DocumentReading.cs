using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// How much of what happened around a document the current user reads (its history, its comments).
/// </summary>
/// <param name="Document">The document (without its collections).</param>
/// <param name="Since">
/// The moment the user was put on the route, for whoever sees the document only as its participant: nothing that happened
/// before it is theirs to read. <see langword="null"/> for the author and whoever sees the documents of its unit.
/// </param>
internal sealed record DocumentReading(Document Document, DateTimeOffset? Since)
{
    /// <summary>
    /// Gets a value indicating whether everything that happened around the document is the user's to read.
    /// </summary>
    public bool IsWhole => Since is null;
}
