namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// The outcome of the check of a token.
/// </summary>
/// <param name="Identity">Whom it proves, or <see langword="null"/> when it was refused.</param>
/// <param name="Problem">Why it was refused: a constant of the code for the log, nothing of the token.</param>
internal sealed record SsoTokenCheck(SsoIdentity? Identity, string? Problem);
