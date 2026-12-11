namespace ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;

/// <summary>
/// The answer of <c>POST /api/v1/signing/tax-number/challenge</c>: the account's taxpayer number is bound already, or the
/// challenge to sign.
/// </summary>
/// <param name="Confirmed">Whether the account's number is confirmed already (then the rest is empty).</param>
/// <param name="Challenge">
/// The opaque token to send back with the signature (<c>POST /api/v1/signing/tax-number/confirmation</c>).
/// </param>
/// <param name="Data">
/// The exact bytes to sign, in base64: a Ukrainian statement in UTF-8 naming the number, the account, a one-time code and
/// the moment. Sign them as an enveloped CAdES signature (the bytes inside the <c>.p7s</c> file).
/// </param>
/// <param name="ExpiresAt">Until when the challenge may be answered.</param>
public sealed record TaxNumberChallengeDto(bool Confirmed, string? Challenge, string? Data, DateTimeOffset? ExpiresAt);
