namespace ODC.Modules.Documents.Acquaintance.Dtos;

/// <summary>
/// A round of acquaintance that waits for the person a list of documents is made for.
/// </summary>
/// <param name="RoundId">The round.</param>
/// <param name="DueAt">The end of its last day, if there is one.</param>
/// <param name="RequiresSignature">Whether the acknowledgement is signed.</param>
/// <param name="FileSha256">The digest of the document's file, which the acknowledgement names.</param>
public sealed record AwaitedAcquaintanceDto(Guid RoundId, DateTimeOffset? DueAt, bool RequiresSignature, string FileSha256);
