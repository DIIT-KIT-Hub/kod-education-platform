namespace ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;

/// <summary>
/// The statement to sign.
/// </summary>
/// <param name="Challenge">The token that comes back with the signature.</param>
/// <param name="Data">The statement (UTF-8 in base64): the browser shows it whole and signs exactly these bytes.</param>
/// <param name="ExpiresAt">Until when it may be signed.</param>
public sealed record ExternalChallengeDto(string Challenge, string Data, DateTimeOffset ExpiresAt);
