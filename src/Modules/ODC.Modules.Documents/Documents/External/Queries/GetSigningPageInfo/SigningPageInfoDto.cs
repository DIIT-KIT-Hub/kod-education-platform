namespace ODC.Modules.Documents.Documents.External.Queries.GetSigningPageInfo;

/// <summary>
/// What anybody may know of the cabinet's letters: it helps to tell a real one from a forgery.
/// </summary>
/// <param name="SiteUrl">The one address the letters lead to.</param>
/// <param name="SenderDomain">The domain the letters come from, or <see langword="null"/> while the cabinet sends none.</param>
/// <param name="ExternalSigning">Whether documents are signed here without an account.</param>
/// <param name="PublicSigning">Whether anybody may sign a file of their own here without an account.</param>
/// <param name="EuropeanSigners">Whether a person with a key issued in the EU may be invited to sign.</param>
public sealed record SigningPageInfoDto(string SiteUrl, string? SenderDomain, bool ExternalSigning, bool PublicSigning, bool EuropeanSigners);
