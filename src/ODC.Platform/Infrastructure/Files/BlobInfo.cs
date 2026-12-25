namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// A stored file as a store lists it.
/// </summary>
/// <param name="Name">Its name in the store (parts separated by <c>/</c>).</param>
/// <param name="Size">Its size in bytes, encrypted.</param>
/// <param name="ModifiedAt">When it was last written.</param>
internal sealed record BlobInfo(string Name, long Size, DateTimeOffset ModifiedAt);
