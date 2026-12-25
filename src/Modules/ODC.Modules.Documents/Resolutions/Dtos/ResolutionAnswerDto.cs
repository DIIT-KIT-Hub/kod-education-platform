namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// A document a report names, for whoever sees it.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">Its title.</param>
public sealed record ResolutionAnswerDto(Guid DocumentId, string? RegistrationNumber, string Title);
