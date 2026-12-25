using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// A document that waits for somebody.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="WaitingSince">Since when it waits on its present stage.</param>
/// <param name="DueAt">The deadline of the stage, if it has one.</param>
/// <param name="WaitingFor">Whom it waits for.</param>
public sealed record WaitingDocumentDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    DateTimeOffset WaitingSince,
    DateTimeOffset? DueAt,
    IReadOnlyList<UserRefDto> WaitingFor);
