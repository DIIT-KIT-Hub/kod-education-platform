using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Issues the unique registration numbers of documents.
/// </summary>
public interface IDocumentNumberGenerator
{
    /// <summary>
    /// Returns the next registration number of a type (e.g. <c>2026/000123</c>). It belongs to the transaction that
    /// registers the document.
    /// </summary>
    /// <param name="type">The type: its template, and whether it counts on its own.</param>
    /// <param name="unitCode">The code of the unit the document belongs to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The registration number.</returns>
    Task<string> GetNextAsync(DocumentType type, string unitCode, CancellationToken cancellationToken);
}
