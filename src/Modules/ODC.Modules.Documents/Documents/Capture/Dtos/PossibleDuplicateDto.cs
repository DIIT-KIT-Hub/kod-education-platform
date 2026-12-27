namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// Another document of the same counterparty with the same number.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Number">Its registration number.</param>
/// <param name="Title">Its title.</param>
/// <param name="IsSame">Whether its date and its amount are the same too, as far as both are known.</param>
public sealed record PossibleDuplicateDto(
    Guid DocumentId,
    string? Number,
    string Title,
    bool IsSame);
