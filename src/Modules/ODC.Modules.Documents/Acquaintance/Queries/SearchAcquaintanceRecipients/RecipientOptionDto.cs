using ODC.Modules.Documents.Acquaintance.Domain;

namespace ODC.Modules.Documents.Acquaintance.Queries.SearchAcquaintanceRecipients;

/// <summary>
/// Something the recipients of a round may be chosen by.
/// </summary>
/// <param name="Kind">A unit, a position, a group or a person.</param>
/// <param name="Id">The unit (of a position too), the group or the person.</param>
/// <param name="RoleId">The role of a position.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Detail">The position of a person.</param>
public sealed record RecipientOptionDto(AcquaintanceSourceKind Kind, Guid Id, Guid? RoleId, string Name, string? Detail);
