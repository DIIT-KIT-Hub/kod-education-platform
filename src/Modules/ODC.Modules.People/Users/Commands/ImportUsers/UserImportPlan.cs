using ODC.Modules.People.Users.Dtos;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// A validated import group for a single e-mail.
/// </summary>
/// <param name="Row">The first row number.</param>
/// <param name="Email">The normalized e-mail.</param>
/// <param name="Data">The first row with the personal data.</param>
/// <param name="Positions">The valid positions.</param>
/// <param name="HasPositionRows">Whether the file has any position rows for the e-mail.</param>
/// <param name="IsActive">The account state.</param>
/// <param name="TaxNumber">The taxpayer number to set (normalized), or <see langword="null"/> to keep the stored one.</param>
internal sealed record UserImportPlan(int Row, string Email, UserSheetRow Data, List<PositionInputDto> Positions, bool HasPositionRows, bool IsActive, string? TaxNumber);
