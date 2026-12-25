namespace ODC.Modules.Documents.Documents.Packages.Dtos;

/// <summary>
/// The main document of an annex.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">Its title, as the current user sees it.</param>
public sealed record MainDocumentDto(Guid Id, string? RegistrationNumber, string Title);
