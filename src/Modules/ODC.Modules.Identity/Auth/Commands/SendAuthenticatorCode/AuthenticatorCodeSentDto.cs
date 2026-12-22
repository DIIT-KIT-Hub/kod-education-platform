namespace ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;

/// <summary>
/// A code e-mailed to the account's address.
/// </summary>
/// <param name="Token">The opaque token to send back with the code (the server keeps nothing).</param>
/// <param name="ExpiresAt">When the code stops being valid.</param>
public sealed record AuthenticatorCodeSentDto(string Token, DateTimeOffset ExpiresAt);
