using ODC.Modules.Documents.Acquaintance.Domain;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// What a part of the recipients is chosen by.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Id">The unit, the group or the person.</param>
/// <param name="RoleId">The role of a position.</param>
/// <param name="WithSubUnits">Whether the units inside the unit count too.</param>
public sealed record RecipientChoice(AcquaintanceSourceKind Kind, Guid Id, Guid? RoleId, bool WithSubUnits);
