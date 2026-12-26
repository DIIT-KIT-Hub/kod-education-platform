namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Why the text of a file could not be read, as it is stored.
/// </summary>
internal static class TextFailureCodes
{
    /// <summary>The file is encrypted.</summary>
    public const string Encrypted = "encrypted";

    /// <summary>The file is broken, or built in a way the reader refuses.</summary>
    public const string Damaged = "damaged";

    /// <summary>The file is beyond the limits of the reader.</summary>
    public const string TooComplex = "too_complex";

    /// <summary>The text is in an unknown encoding (not Unicode).</summary>
    public const string Encoding = "encoding";

    /// <summary>The storage did not give the file; it is tried again.</summary>
    public const string Storage = "storage";

    /// <summary>The document names the file no more, so there is nothing to read; never stored.</summary>
    public const string Gone = "gone";

    /// <summary>The words of a scan could not be recognized, and it is not tried again.</summary>
    public const string Unrecognized = "unrecognized";

    /// <summary>Anything else; the log tells more.</summary>
    public const string Unexpected = "unexpected";
}
