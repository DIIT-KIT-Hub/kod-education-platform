namespace ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;

/// <summary>
/// A template as whoever keeps the types sees it.
/// </summary>
/// <param name="Id">The template.</param>
/// <param name="Name">The name.</param>
/// <param name="DocumentTypeId">The type of documents made from it.</param>
/// <param name="FileName">The name of the file.</param>
/// <param name="FileSize">The size of the file in bytes.</param>
/// <param name="Placeholders">The places the file holds.</param>
/// <param name="UnknownPlaceholders">Those of them nothing fills in: with any, the template is not offered to authors.</param>
/// <param name="IsActive">Whether authors may choose it.</param>
/// <param name="UploadedAt">When the file was uploaded.</param>
/// <param name="UploadedBy">Who uploaded the file.</param>
/// <param name="CanDelete">Whether it may be deleted now: no document was made from it.</param>
public sealed record DocumentTemplateDto(
    Guid Id,
    string Name,
    Guid DocumentTypeId,
    string FileName,
    long FileSize,
    IReadOnlyList<string> Placeholders,
    IReadOnlyList<string> UnknownPlaceholders,
    bool IsActive,
    DateTimeOffset UploadedAt,
    string UploadedBy,
    bool CanDelete);
