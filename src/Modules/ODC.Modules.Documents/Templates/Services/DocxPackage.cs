using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Templates.Services;

/// <summary>
/// The parts of a .docx file in memory, read within limits: a file whose parts unpack beyond them, one with macros and one
/// that refers to anything outside itself is refused, so nothing of it is ever fetched or run when it is made a PDF. Parts
/// nobody changed are written back byte for byte.
/// </summary>
internal sealed class DocxPackage
{
    /// <summary>
    /// How many parts a file may have.
    /// </summary>
    public const int MaxParts = 200;

    /// <summary>
    /// How much the parts may take unpacked.
    /// </summary>
    public const long MaxUnpackedSize = 50L * 1024 * 1024;

    /// <summary>
    /// How much one part with text may take.
    /// </summary>
    public const int MaxTextPartSize = 10 * 1024 * 1024;

    /// <summary>
    /// How many times smaller than its content a large part may be.
    /// </summary>
    public const int MaxRatio = 200;

    /// <summary>
    /// How deep the elements of a part may be nested.
    /// </summary>
    public const int MaxDepth = 200;

    /// <summary>
    /// The size up to which the ratio is not asked: short XML of repeated tags is packed very well.
    /// </summary>
    private const long RatioFreeSize = 1024 * 1024;

    /// <summary>
    /// The part that names the types of the others.
    /// </summary>
    private const string ContentTypesPart = "[Content_Types].xml";

    /// <summary>
    /// The beginning of the types of the parts with text.
    /// </summary>
    private const string WordType = "application/vnd.openxmlformats-officedocument.wordprocessingml.";

    /// <summary>
    /// The type of the main part of a document (not of a .dotx or a file with macros).
    /// </summary>
    private const string MainType = WordType + "document.main+xml";

    /// <summary>
    /// The types of the parts whose text a template may have places in.
    /// </summary>
    private static readonly string[] TextTypes =
    [
        MainType,
        WordType + "header+xml",
        WordType + "footer+xml",
        WordType + "footnotes+xml",
        WordType + "endnotes+xml",
    ];

    /// <summary>
    /// The relations of a document to something that is run or brought in: macros, controls, embedded objects, attached
    /// templates, chunks of other formats.
    /// </summary>
    private static readonly string[] ActiveRelations = ["/vbaProject", "/control", "/activeXControlBinary", "/oleObject", "/attachedTemplate", "/aFChunk", "/subDocument", "/frame"];

    /// <summary>
    /// The moment every part of a written file carries, so the same content gives the same bytes.
    /// </summary>
    private static readonly DateTimeOffset PartMoment = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The parts in the order of the file.
    /// </summary>
    private readonly List<(string Name, byte[] Content)> _parts;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocxPackage"/> class.
    /// </summary>
    /// <param name="parts">The parts in the order of the file.</param>
    private DocxPackage(List<(string Name, byte[] Content)> parts)
    {
        _parts = parts;
        TextParts = [];
    }

    /// <summary>
    /// Gets the names of the parts with text: the body, the headers, the footers and the notes.
    /// </summary>
    public IReadOnlyList<string> TextParts { get; private set; }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="content">The bytes of the file.</param>
    /// <returns>The parts.</returns>
    /// <exception cref="DomainException">The file is no safe .docx.</exception>
    public static DocxPackage Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            var package = new DocxPackage(ReadParts(content));
            package.CheckRelations();
            package.TextParts = package.FindTextParts();
            return package;
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or NotSupportedException or EndOfStreamException)
        {
            throw Unreadable();
        }
    }

    /// <summary>
    /// Reads a part as XML, white space included.
    /// </summary>
    /// <param name="name">The name of the part.</param>
    /// <returns>The document.</returns>
    /// <exception cref="DomainException">The part is too large or too deep.</exception>
    public XDocument ReadXml(string name)
    {
        var content = _parts.Find(p => p.Name == name).Content ?? throw Unreadable();
        if (content.Length > MaxTextPartSize)
        {
            throw TooLarge();
        }

        try
        {
            using (var scan = CreateReader(content))
            {
                while (scan.Read())
                {
                    if (scan.Depth > MaxDepth)
                    {
                        throw TooLarge();
                    }
                }
            }

            using var reader = CreateReader(content);
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            // A part that is no XML the reader takes — a DTD, an entity, a broken tag — is found only when it is read,
            // which happens after the package was opened: the same refusal, never a failure of the server (security
            // test of 2026-12-28).
            throw Unreadable();
        }
    }

    /// <summary>
    /// Puts changed XML in place of a part.
    /// </summary>
    /// <param name="name">The name of the part.</param>
    /// <param name="xml">The changed document.</param>
    public void Replace(string name, XDocument xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), NewLineHandling = NewLineHandling.None }))
        {
            xml.Save(writer);
        }

        _parts[_parts.FindIndex(p => p.Name == name)] = (name, buffer.ToArray());
    }

    /// <summary>
    /// Writes the parts as a file.
    /// </summary>
    /// <returns>The bytes of the file.</returns>
    public byte[] Write()
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in _parts)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = PartMoment;
                using var stream = entry.Open();
                stream.Write(content);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// The digest of the content of the parts, whatever way they are packed.
    /// </summary>
    /// <returns>The lowercase hexadecimal SHA-256.</returns>
    public string Digest()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[sizeof(long)];
        foreach (var (name, content) in _parts)
        {
            foreach (var bytes in (byte[][])[Encoding.UTF8.GetBytes(name), content])
            {
                BinaryPrimitives.WriteInt64BigEndian(length, bytes.Length);
                hash.AppendData(length);
                hash.AppendData(bytes);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// The refusal of a file that is no readable .docx.
    /// </summary>
    /// <returns>The exception to throw.</returns>
    private static DomainException Unreadable() => new(Texts.T("Файл не вдалося прочитати як документ Word (.docx). Збережіть його ще раз у форматі .docx і завантажте знову."));

    /// <summary>
    /// The refusal of a file beyond the limits.
    /// </summary>
    /// <returns>The exception.</returns>
    private static DomainException TooLarge() => new(Texts.T("Файл шаблону надто великий або складний. Приберіть із нього зайві зображення й вкладення."));

    /// <summary>
    /// The refusal of a file with something that is run.
    /// </summary>
    /// <returns>The exception that names it.</returns>
    private static DomainException Active() => new(Texts.T("Шаблон містить макроси, елементи керування або вбудовані об'єкти. Приберіть їх і збережіть файл у форматі .docx."));

    /// <summary>
    /// Opens XML without a DTD, entities or anything outside the text.
    /// </summary>
    /// <param name="content">The text.</param>
    /// <returns>The reader.</returns>
    private static XmlReader CreateReader(byte[] content)
        => XmlReader.Create(new MemoryStream(content, writable: false), new XmlReaderSettings
        {
            CloseInput = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxTextPartSize,
        });

    /// <summary>
    /// Unpacks the parts within the limits, trusting no size the file declares.
    /// </summary>
    /// <param name="content">The bytes of the file.</param>
    /// <returns>The parts.</returns>
    private static List<(string Name, byte[] Content)> ReadParts(byte[] content)
    {
        using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        if (archive.Entries.Count > MaxParts)
        {
            throw TooLarge();
        }

        var parts = new List<(string Name, byte[] Content)>(archive.Entries.Count);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = 0L;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (name.EndsWith('/') && entry.Length == 0)
            {
                continue;
            }

            if (name.Length == 0 || name[0] == '/' || name.Contains('\\', StringComparison.Ordinal) || name.Split('/').Contains("..") || !names.Add(name))
            {
                throw Unreadable();
            }

            total += entry.Length;
            if (total > MaxUnpackedSize || (entry.Length > RatioFreeSize && entry.Length / Math.Max(1, entry.CompressedLength) > MaxRatio))
            {
                throw TooLarge();
            }

            var part = new byte[entry.Length];
            using var stream = entry.Open();
            stream.ReadExactly(part);
            if (stream.ReadByte() >= 0)
            {
                throw Unreadable();
            }

            parts.Add((name, part));
        }

        return parts;
    }

    /// <summary>
    /// Makes sure nothing of the file leads outside it or is run.
    /// </summary>
    private void CheckRelations()
    {
        foreach (var name in _parts.Select(static p => p.Name).ToList())
        {
            if (name.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase) || name.EndsWith("vbaData.xml", StringComparison.OrdinalIgnoreCase))
            {
                throw Active();
            }

            if (!name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var relation in ReadXml(name).Descendants().Where(static e => e.Name.LocalName == "Relationship"))
            {
                var type = (string?)relation.Attribute("Type") ?? string.Empty;
                if (Array.Exists(ActiveRelations, active => type.EndsWith(active, StringComparison.OrdinalIgnoreCase)))
                {
                    throw Active();
                }

                if (string.Equals((string?)relation.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
                {
                    throw new DomainException(Texts.T("Шаблон посилається на щось поза файлом: вебсторінку, пов'язане зображення або інший документ. Приберіть такі посилання й завантажте файл ще раз."));
                }
            }
        }
    }

    /// <summary>
    /// Finds the parts with text by the types the file names.
    /// </summary>
    /// <returns>The names, the body first.</returns>
    private List<string> FindTextParts()
    {
        var types = ReadXml(ContentTypesPart).Descendants()
            .Select(static e => (Part: ((string?)e.Attribute("PartName"))?.TrimStart('/'), Type: (string?)e.Attribute("ContentType") ?? string.Empty))
            .ToList();
        if (types.Exists(static t => t.Type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || t.Type.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)))
        {
            throw Active();
        }

        var found = new List<string>();
        foreach (var type in TextTypes)
        {
            found.AddRange(types
                .Where(t => t.Part is not null && string.Equals(t.Type, type, StringComparison.OrdinalIgnoreCase))
                .Select(t => _parts.Find(p => string.Equals(p.Name, t.Part, StringComparison.OrdinalIgnoreCase)).Name ?? throw Unreadable()));
            if (type == MainType && found.Count != 1)
            {
                throw Unreadable();
            }
        }

        return [.. found.Distinct(StringComparer.Ordinal)];
    }
}
