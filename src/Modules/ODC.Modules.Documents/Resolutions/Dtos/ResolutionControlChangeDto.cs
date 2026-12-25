using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// One taking of a resolution under control, or off it.
/// </summary>
/// <param name="IsControlled">Whether it is watched from then on.</param>
/// <param name="Reason">Why, always said of taking it off.</param>
/// <param name="By">Who decided it.</param>
/// <param name="ChangedAt">When.</param>
public sealed record ResolutionControlChangeDto(bool IsControlled, string? Reason, UserRefDto By, DateTimeOffset ChangedAt);
