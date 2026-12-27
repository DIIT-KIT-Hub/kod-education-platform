using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Dtos;

/// <summary>
/// What the look for a requisite came to.
/// </summary>
/// <param name="Requisite">The requisite.</param>
/// <param name="Outcome">Whether the text has it.</param>
public sealed record RequisiteCheckDto(
    Requisite Requisite,
    RequisiteOutcome Outcome);
