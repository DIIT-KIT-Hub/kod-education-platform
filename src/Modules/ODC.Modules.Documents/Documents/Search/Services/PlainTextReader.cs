using System.Text;
using System.Text.Unicode;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads text files (TXT, CSV, XML, JSON) as they are: in the encoding their byte order mark names, else in UTF-8. A file in
/// an older encoding is refused rather than indexed as garbage; only where a person looks at what was read (the lines are
/// kept) is it taken for windows-1251, the encoding of the older Ukrainian programs.
/// </summary>
internal static class PlainTextReader
{
    /// <summary>
    /// The characters read at once.
    /// </summary>
    private const int Chunk = 16 * 1024;

    /// <summary>
    /// The code page of the older Ukrainian programs.
    /// </summary>
    private const int Cyrillic = 1251;

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    public static void Read(byte[] content, TextCollector text)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        using var reader = new StreamReader(new MemoryStream(content, writable: false), EncodingOf(content, text.KeepsLines), detectEncodingFromByteOrderMarks: true);
        var buffer = new char[Chunk];
        try
        {
            int read;
            while (!text.IsFull && (read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                text.Append(buffer.AsSpan(0, read));
            }
        }
        catch (DecoderFallbackException exception)
        {
            throw new TextExtractionException("The text is not UTF-8.", exception) { Code = TextFailureCodes.Encoding };
        }
    }

    /// <summary>
    /// The encoding of a file that names none by a byte order mark.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="mayBeOlder">Whether what is no UTF-8 may be read in the older encoding.</param>
    /// <returns>The encoding.</returns>
    private static Encoding EncodingOf(byte[] content, bool mayBeOlder)
        => mayBeOlder && !Utf8.IsValid(content) && CodePagesEncodingProvider.Instance.GetEncoding(Cyrillic) is { } older
            ? older
            : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
}
