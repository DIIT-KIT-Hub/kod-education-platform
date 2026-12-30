namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What an import is given.
/// </summary>
/// <param name="Content">The file: already scanned for malware, seekable; the job disposes it.</param>
/// <param name="FileName">Its name.</param>
/// <param name="Length">Its length in bytes.</param>
/// <param name="Options">The choices the person made beside the file, by their names (an empty map without any).</param>
public sealed record ImportInput(Stream Content, string FileName, long Length, IReadOnlyDictionary<string, string> Options);
