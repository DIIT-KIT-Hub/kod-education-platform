namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A type of documents by its name.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">The name.</param>
/// <param name="IsActive">Whether it is offered for new documents.</param>
public sealed record DocumentTypeNameDto(
    Guid Id,
    string Name,
    bool IsActive);
