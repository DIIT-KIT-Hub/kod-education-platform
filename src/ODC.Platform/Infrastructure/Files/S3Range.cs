namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a request for a part of an object answered.
/// </summary>
/// <param name="Count">How many bytes were read.</param>
/// <param name="Length">The size of the whole object.</param>
/// <param name="Version">Its version (the entity tag).</param>
internal readonly record struct S3Range(int Count, long Length, string Version);
