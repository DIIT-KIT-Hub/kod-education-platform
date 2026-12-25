namespace ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;

/// <summary>
/// A unit of the people of a round.
/// </summary>
/// <param name="Id">The unit.</param>
/// <param name="Name">Its name when its people were added.</param>
/// <param name="Recipients">How many people of it are in the round.</param>
/// <param name="Acknowledged">How many of them acknowledged the document.</param>
public sealed record AcquaintanceUnitDto(Guid Id, string Name, int Recipients, int Acknowledged);
