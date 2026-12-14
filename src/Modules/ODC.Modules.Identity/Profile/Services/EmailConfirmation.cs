namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// What a token to confirm the account's address carries (<see cref="EmailConfirmations"/>).
/// </summary>
/// <param name="UserId">The account.</param>
/// <param name="Email">The address the code was e-mailed to: only while the account still holds it does the code confirm
/// it.</param>
/// <param name="Code">The six-digit code e-mailed to that address.</param>
/// <param name="IssuedAt">When it was issued (whole seconds).</param>
/// <param name="PreviousCode">The code e-mailed before it to the same address for the same account, which the token
/// still accepts while that code is in force (review R1-Y03: an e-mail that arrives late after the owner asked again), or
/// <see langword="null"/>.</param>
/// <param name="PreviousIssuedAt">When the previous code was issued.</param>
internal sealed record EmailConfirmation(
    Guid UserId,
    string Email,
    string Code,
    DateTimeOffset IssuedAt,
    string? PreviousCode = null,
    DateTimeOffset? PreviousIssuedAt = null);
