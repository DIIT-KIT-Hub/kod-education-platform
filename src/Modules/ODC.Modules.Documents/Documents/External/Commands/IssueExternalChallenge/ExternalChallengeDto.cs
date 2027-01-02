using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;

/// <summary>
/// The statement to sign.
/// </summary>
/// <param name="Challenge">The token that comes back with the signature.</param>
/// <param name="Data">The statement (UTF-8 in base64): the browser shows it whole and signs exactly these bytes.</param>
/// <param name="ExpiresAt">Until when it may be signed.</param>
/// <param name="Format">
/// The format the statement is signed in by a person who signs in a program of their own (with a key issued in the EU): the
/// data are then a file to download, sign whole and bring back. Nothing for a statement signed in the browser.
/// </param>
/// <param name="FileName">The name the statement is saved under, for such a person.</param>
/// <param name="ContentType">The content type of that file.</param>
public sealed record ExternalChallengeDto(string Challenge, string Data, DateTimeOffset ExpiresAt, SignatureFormat? Format, string? FileName, string? ContentType);
