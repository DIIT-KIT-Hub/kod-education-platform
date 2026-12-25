using ODC.Modules.Documents.Acquaintance.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Queries.GetAcquaintanceSheet;

/// <summary>
/// The head of a round's sheet.
/// </summary>
/// <param name="RegistrationNumber">The document's number, if it has one yet.</param>
/// <param name="Title">Its title.</param>
/// <param name="CompletedAt">When its route ended.</param>
/// <param name="FileSha256">The digest of its file.</param>
/// <param name="Round">The round with its numbers.</param>
/// <param name="Sources">The units, positions and groups its people were chosen by.</param>
/// <param name="Units">The units of its people with their numbers.</param>
/// <param name="NewEmployees">How many people joined those units, positions and groups since and are not in the round.</param>
/// <param name="RemindedToday">Whether its people were reminded today, so no other reminder goes.</param>
public sealed record AcquaintanceSheetDto(
    string? RegistrationNumber,
    string Title,
    DateTimeOffset? CompletedAt,
    string FileSha256,
    AcquaintanceRoundDto Round,
    IReadOnlyList<string> Sources,
    IReadOnlyList<AcquaintanceUnitDto> Units,
    int NewEmployees,
    bool RemindedToday);
