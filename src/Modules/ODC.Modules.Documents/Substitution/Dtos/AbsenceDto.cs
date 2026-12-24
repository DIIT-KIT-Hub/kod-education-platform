using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Substitution.Dtos;

/// <summary>
/// An absence of a member of the organization.
/// </summary>
/// <param name="Id">The absence.</param>
/// <param name="Member">Who is away.</param>
/// <param name="Substitute">Who acts for them.</param>
/// <param name="StartsOn">The first day, in Kyiv time.</param>
/// <param name="EndsOn">The last day.</param>
/// <param name="Note">What the person added; only for the person and whoever manages them.</param>
/// <param name="IsCurrent">Whether it goes on today.</param>
public sealed record AbsenceDto(Guid Id, UserRefDto Member, UserRefDto Substitute, DateOnly StartsOn, DateOnly EndsOn, string? Note, bool IsCurrent);
