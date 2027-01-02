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
/// <param name="IsOnRoute">Whether the user is on the route of the document, or stands in for somebody who is.</param>
/// <param name="IsOnlyInRoom">Whether only a deal room shows the user the document: they read it and write nothing.</param>
internal sealed record DocumentReading(Document Document, DateTimeOffset? Since, bool IsOnRoute = false, bool IsOnlyInRoom = false)
{
    /// <summary>
    /// Gets the moment since which the annulled signatures, with the versions they were made under, and the former refusals
    /// are the user's to read; <see langword="null"/> for all of them. The participants decide about the document, so its
    /// route shows them all; a round of acquaintance, a resolution, a contract or an appeal opens the document as it is
    /// (review R2-E03).
    /// </summary>
    public DateTimeOffset? FormerSince => IsOnRoute ? null : Since;

    /// <summary>
    /// Gets a value indicating whether everything that happened around the document is the user's to read.
    /// </summary>
    public bool IsWhole => Since is null;
}
