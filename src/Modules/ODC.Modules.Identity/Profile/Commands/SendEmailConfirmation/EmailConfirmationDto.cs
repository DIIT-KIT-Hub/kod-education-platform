namespace ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;

/// <summary>
/// A code e-mailed to the account's address: the browser sends the token back with the code the owner typed
/// (<c>POST /api/v1/profile/email/confirmation</c>).
/// </summary>
/// <param name="Token">The opaque token (the server keeps nothing).</param>
/// <param name="ExpiresAt">When the code stops being valid.</param>
public sealed record EmailConfirmationDto(string Token, DateTimeOffset ExpiresAt);
