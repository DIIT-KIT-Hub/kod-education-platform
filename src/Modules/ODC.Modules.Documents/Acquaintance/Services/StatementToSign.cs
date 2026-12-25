namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// A statement of acquaintance a person was given to sign.
/// </summary>
/// <param name="UserId">Whom it was given to.</param>
/// <param name="EntryId">Their place in the round.</param>
/// <param name="FileSha256">The digest of the document's file it names.</param>
/// <param name="IssuedAt">When it was made.</param>
/// <param name="Text">The very bytes to sign (UTF-8).</param>
internal sealed record StatementToSign(Guid UserId, Guid EntryId, string FileSha256, DateTimeOffset IssuedAt, byte[] Text);
