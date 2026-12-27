using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// A value read in a file, proposed for one field of its card. Nothing takes it but a person.
/// </summary>
/// <param name="Field">The field.</param>
/// <param name="Value">The value in one written form: a day as <c>yyyy-MM-dd</c>, an amount with a point and two decimals.</param>
/// <param name="Display">The value as people read it.</param>
/// <param name="CounterpartyId">The record of the directory the value is.</param>
/// <param name="DocumentId">The document the value names (of <see cref="CapturedField.AnswerTo"/>).</param>
/// <param name="Level">How much speaks for it.</param>
/// <param name="Reasons">Why it is proposed.</param>
/// <param name="Snippet">The place in the text, plain, at most 200 characters.</param>
public sealed record CapturedValueDto(
    CapturedField Field,
    string Value,
    string Display,
    Guid? CounterpartyId,
    Guid? DocumentId,
    CaptureLevel Level,
    IReadOnlyList<CaptureReason> Reasons,
    string Snippet);
