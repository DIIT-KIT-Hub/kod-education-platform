using System.Collections.Frozen;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Files;

/// <summary>
/// Checks that the first bytes of an uploaded file match its extension (PDF, the ZIP packages of OOXML, ODF and ASiC,
/// the compound files of the older Office formats, images, audio, video, archives, text), so a renamed executable or
/// HTML page is refused where the extension alone would let it through. Every extension a module accepts has a
/// signature; an extension without one never matches.
/// </summary>
public static class FileSignatures
{
    /// <summary>
    /// How many first bytes the checks read (a PDF header may follow a little junk within them).
    /// </summary>
    public const int HeaderLength = 1024;

    /// <summary>
    /// The signature of each extension.
    /// </summary>
    private static readonly FrozenDictionary<string, Kind> Kinds = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = Kind.Pdf,
        [".docx"] = Kind.Zip,
        [".xlsx"] = Kind.Zip,
        [".pptx"] = Kind.Zip,
        [".odt"] = Kind.Zip,
        [".ods"] = Kind.Zip,
        [".odp"] = Kind.Zip,
        [".zip"] = Kind.Zip,
        [".asics"] = Kind.Zip,
        [".asice"] = Kind.Zip,
        [".doc"] = Kind.OleCompound,
        [".xls"] = Kind.OleCompound,
        [".ppt"] = Kind.OleCompound,
        [".rtf"] = Kind.Rtf,
        [".txt"] = Kind.Text,
        [".csv"] = Kind.Text,
        [".md"] = Kind.Text,
        [".json"] = Kind.Text,
        [".xml"] = Kind.Text,
        [".p7s"] = Kind.Pkcs7,
        [".jpg"] = Kind.Jpeg,
        [".jpeg"] = Kind.Jpeg,
        [".png"] = Kind.Png,
        [".webp"] = Kind.Webp,
        [".gif"] = Kind.Gif,
        [".avif"] = Kind.IsoMedia,
        [".heic"] = Kind.IsoMedia,
        [".mp4"] = Kind.IsoMedia,
        [".m4a"] = Kind.IsoMedia,
        [".mov"] = Kind.IsoMedia,
        [".mp3"] = Kind.Mp3,
        [".wav"] = Kind.Wave,
        [".webm"] = Kind.Matroska,
        [".7z"] = Kind.SevenZip,
        [".rar"] = Kind.Rar,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The signatures a file may have.
    /// </summary>
    private enum Kind
    {
        /// <summary>
        /// <c>%PDF-</c> within the first bytes.
        /// </summary>
        Pdf,

        /// <summary>
        /// A ZIP local file header (OOXML, ODF, ASiC, ZIP).
        /// </summary>
        Zip,

        /// <summary>
        /// A compound file (DOC, XLS, PPT).
        /// </summary>
        OleCompound,

        /// <summary>
        /// <c>{\rtf</c>.
        /// </summary>
        Rtf,

        /// <summary>
        /// Text: no NUL byte, unless it starts with a UTF-16 byte order mark.
        /// </summary>
        Text,

        /// <summary>
        /// A DER SEQUENCE, or the same in Base64 or PEM text.
        /// </summary>
        Pkcs7,

        /// <summary>
        /// JPEG.
        /// </summary>
        Jpeg,

        /// <summary>
        /// PNG.
        /// </summary>
        Png,

        /// <summary>
        /// WebP (a RIFF container).
        /// </summary>
        Webp,

        /// <summary>
        /// GIF.
        /// </summary>
        Gif,

        /// <summary>
        /// The ISO base media file format (<c>ftyp</c>): MP4, M4A, MOV, HEIF, AVIF.
        /// </summary>
        IsoMedia,

        /// <summary>
        /// MP3 (an ID3 tag or a frame).
        /// </summary>
        Mp3,

        /// <summary>
        /// WAV (a RIFF container).
        /// </summary>
        Wave,

        /// <summary>
        /// WebM (Matroska).
        /// </summary>
        Matroska,

        /// <summary>
        /// 7-Zip.
        /// </summary>
        SevenZip,

        /// <summary>
        /// RAR.
        /// </summary>
        Rar,
    }

    /// <summary>
    /// Whether an extension has a signature.
    /// </summary>
    /// <param name="extension">The extension with its dot.</param>
    /// <returns>The result.</returns>
    public static bool IsKnown(string extension) => Kinds.ContainsKey(extension);

    /// <summary>
    /// Whether the first bytes of a file match the extension of its name.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="header">The first bytes (up to <see cref="HeaderLength"/>).</param>
    /// <returns>Whether the content is what the name says.</returns>
    public static bool Matches(string fileName, ReadOnlySpan<byte> header)
        => Kinds.TryGetValue(Path.GetExtension(fileName ?? string.Empty), out var kind) && Matches(kind, header);

    /// <summary>
    /// Reads the first bytes of an upload, checks them against its name and rewinds the stream.
    /// </summary>
    /// <param name="content">The upload (seekable, at its start).</param>
    /// <param name="fileName">The file name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the content is what the name says.</returns>
    public static async Task<bool> MatchesAsync(Stream content, string fileName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanSeek)
        {
            throw new ArgumentException("The upload must be seekable to check its content.", nameof(content));
        }

        var start = content.Position;
        var header = new byte[HeaderLength];
        var length = 0;
        int read;
        while (length < header.Length && (read = await content.ReadAsync(header.AsMemory(length), cancellationToken)) > 0)
        {
            length += read;
        }

        content.Position = start;
        return Matches(fileName, header.AsSpan(0, length));
    }

    /// <summary>
    /// The refusal of a file whose content is not what its name says.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The error <c>file_content_mismatch</c>.</returns>
    public static Error Mismatch(string fileName)
        => Error.Validation(Texts.T("Вміст файлу «{0}» не відповідає його типу. Перевірте, що файл не пошкоджений і має правильне розширення.", fileName), "file_content_mismatch");

    /// <summary>
    /// Checks the first bytes against a signature.
    /// </summary>
    /// <param name="kind">The signature.</param>
    /// <param name="header">The first bytes.</param>
    /// <returns>The result.</returns>
    private static bool Matches(Kind kind, ReadOnlySpan<byte> header) => kind switch
    {
        Kind.Pdf => header.IndexOf("%PDF-"u8) >= 0,
        Kind.Zip => header.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]),
        Kind.OleCompound => header.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]),
        Kind.Rtf => header.StartsWith("{\\rtf"u8),
        Kind.Text => IsText(header),
        Kind.Pkcs7 => header.Length > 0 && (header[0] == 0x30 || IsText(header)),
        Kind.Jpeg => header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        Kind.Png => header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        Kind.Webp => header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
        Kind.Gif => header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8),
        Kind.IsoMedia => header.Length >= 8 && header[4..8].SequenceEqual("ftyp"u8),
        Kind.Mp3 => header.StartsWith("ID3"u8) || (header.Length >= 2 && header[0] == 0xFF && (header[1] & 0xE0) == 0xE0),
        Kind.Wave => header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8),
        Kind.Matroska => header.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]),
        Kind.SevenZip => header.StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]),
        Kind.Rar => header.StartsWith("Rar!\u001A\u0007"u8),
        _ => false,
    };

    /// <summary>
    /// Whether the first bytes look like text: no NUL byte, unless a UTF-16 byte order mark starts them.
    /// </summary>
    /// <param name="header">The first bytes.</param>
    /// <returns>The result.</returns>
    private static bool IsText(ReadOnlySpan<byte> header)
        => header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || header.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]) || !header.Contains((byte)0);
}
