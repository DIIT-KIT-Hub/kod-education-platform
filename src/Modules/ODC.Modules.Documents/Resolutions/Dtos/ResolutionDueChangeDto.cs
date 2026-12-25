using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// One moving of the last day of a resolution.
/// </summary>
/// <param name="PreviousDueOn">The former day, if there was one.</param>
/// <param name="DueOn">The new day.</param>
/// <param name="Reason">Why it was moved.</param>
/// <param name="By">Who moved it.</param>
/// <param name="ChangedAt">When.</param>
public sealed record ResolutionDueChangeDto(DateOnly? PreviousDueOn, DateOnly DueOn, string Reason, UserRefDto? By, DateTimeOffset ChangedAt);
