namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A file with archive time-stamps, or why there is none.
/// </summary>
/// <param name="File">The file, or <see langword="null"/>.</param>
/// <param name="Refusal">The reason when there is no file.</param>
/// <param name="Addition">What was added, proven on the bytes of both files.</param>
internal sealed record CadesArchiveResult(byte[]? File, CadesArchiveRefusal? Refusal, CmsAddition? Addition)
{
    /// <summary>
    /// The result without a file.
    /// </summary>
    /// <param name="refusal">The reason.</param>
    /// <returns>The result.</returns>
    public static CadesArchiveResult Refused(CadesArchiveRefusal refusal) => new(null, refusal, null);
}
