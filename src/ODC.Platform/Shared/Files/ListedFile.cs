namespace ODC.Platform.Shared.Files;

/// <summary>
/// A stored file as a cleanup sees it.
/// </summary>
/// <param name="StorageKey">The key of the content in the storage.</param>
/// <param name="WrittenAt">When it was last written.</param>
public sealed record ListedFile(string StorageKey, DateTimeOffset WrittenAt);
