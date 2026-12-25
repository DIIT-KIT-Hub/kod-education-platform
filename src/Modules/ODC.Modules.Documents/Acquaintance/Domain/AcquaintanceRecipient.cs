namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// A person to add to a round, with the position they hold at that moment.
/// </summary>
/// <param name="MemberId">The person.</param>
/// <param name="UnitId">The unit of their main position.</param>
/// <param name="UnitName">Its name.</param>
/// <param name="Position">Their title there, or the stored name of the role.</param>
internal sealed record AcquaintanceRecipient(Guid MemberId, Guid? UnitId, string? UnitName, string? Position);
