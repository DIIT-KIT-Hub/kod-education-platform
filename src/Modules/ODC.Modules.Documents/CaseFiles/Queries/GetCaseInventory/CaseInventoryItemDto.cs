namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;

/// <summary>
/// A line of the inventory of a case.
/// </summary>
/// <param name="Position">Its place in the order of registration, however the list is sorted.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="RegisteredAt">The moment of registration.</param>
/// <param name="DocumentId">The document, when the user may open it.</param>
/// <param name="Title">The title, when the user sees the document or, once it is destroyed, the documents of its unit.</param>
/// <param name="ActName">The act the document was destroyed by, if it was.</param>
/// <param name="FileSha256">The digest of the file of a destroyed document.</param>
public sealed record CaseInventoryItemDto(
    int Position,
    string? RegistrationNumber,
    DateTimeOffset RegisteredAt,
    Guid? DocumentId,
    string? Title,
    string? ActName,
    string? FileSha256);
