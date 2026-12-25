namespace ODC.Modules.Documents.Acquaintance.Dtos;

/// <summary>
/// How many people a choice comes to.
/// </summary>
/// <param name="Count">How many will be asked.</param>
/// <param name="Acknowledged">How many are left out because they have acknowledged this very file before.</param>
/// <param name="WithoutAccess">How many are left out because they may not open documents at all.</param>
/// <param name="Limit">The most people one round takes.</param>
public sealed record AcquaintanceCountDto(int Count, int Acknowledged, int WithoutAccess, int Limit);
