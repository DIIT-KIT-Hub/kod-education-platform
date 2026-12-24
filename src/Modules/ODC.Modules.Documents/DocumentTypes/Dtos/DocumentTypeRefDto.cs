namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// The type of a document as lists and cards show it.
/// </summary>
/// <param name="Id">The type.</param>
/// <param name="Name">The name (of a built-in type translated).</param>
public sealed record DocumentTypeRefDto(Guid Id, string Name);
