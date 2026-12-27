using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Why an appeal is not considered. Of an anonymous one there is the reason alone: nobody decided it and nobody is told.
/// </summary>
/// <param name="Reason">Why.</param>
/// <param name="DecidedBy">The head who decided it.</param>
/// <param name="DecidedOn">The day of the decision.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
public sealed record AppealSetAsideDto(AppealSetAsideReason Reason, string? DecidedBy, DateOnly? DecidedOn, DateOnly? InformedOn);
