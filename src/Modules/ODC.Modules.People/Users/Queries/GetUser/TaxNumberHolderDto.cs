namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// Another account holding the same taxpayer number as the one on the card (review R2-V03), shown to a platform
/// administrator only.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="Email">Its e-mail.</param>
/// <param name="FullName">Its owner's full name.</param>
/// <param name="ConfirmedAt">When its owner bound the number to it by a signature of the cabinet's statement, if they did.</param>
/// <param name="OrganizationCode">The code of its earliest organization (its card opens there), if it works in one.</param>
public sealed record TaxNumberHolderDto(Guid Id, string Email, string FullName, DateTimeOffset? ConfirmedAt, string? OrganizationCode);
