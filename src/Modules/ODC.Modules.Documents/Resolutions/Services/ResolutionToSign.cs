namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// A statement the author of a resolution was given to sign.
/// </summary>
/// <param name="UserId">The author.</param>
/// <param name="ResolutionId">The resolution.</param>
/// <param name="Wording">Which wording of it the statement repeats.</param>
/// <param name="FileSha256">The digest of the document's file the statement names.</param>
/// <param name="IssuedAt">When it was written.</param>
/// <param name="Text">The exact bytes to sign (UTF-8).</param>
internal sealed record ResolutionToSign(Guid UserId, Guid ResolutionId, int Wording, string FileSha256, DateTimeOffset IssuedAt, byte[] Text);
