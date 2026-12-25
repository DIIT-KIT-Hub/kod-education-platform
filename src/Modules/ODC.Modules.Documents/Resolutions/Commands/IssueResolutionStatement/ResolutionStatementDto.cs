namespace ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;

/// <summary>
/// A statement to sign.
/// </summary>
/// <param name="Token">The opaque token to send back with the signature.</param>
/// <param name="Data">The exact bytes to sign, in base64: a Ukrainian text in UTF-8. Sign them as an enveloped CAdES.</param>
/// <param name="ExpiresAt">Until when the signature is taken.</param>
public sealed record ResolutionStatementDto(string Token, string Data, DateTimeOffset ExpiresAt);
