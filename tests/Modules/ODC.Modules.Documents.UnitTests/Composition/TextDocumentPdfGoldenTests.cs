using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Modules.Documents.UnitTests.Composition;

/// <summary>
/// The PDFs of organizations' texts do not change by themselves: a signed file is made anew from its text only while it stays
/// the same, and the drawing code is shared with the reports of the cabinet (ODC.Platform). The digests of fixed samples are
/// in <c>tests/fixtures/text-document/golden.txt</c>. A deliberate change of the look raises <c>TextDocument.Layout</c> and writes
/// the file again: set <c>ODC_UPDATE_PDF_GOLDEN=1</c> and run this class.
/// </summary>
public sealed partial class TextDocumentPdfGoldenTests
{
    /// <summary>
    /// The switch that writes the expected digests.
    /// </summary>
    private const string Switch = "ODC_UPDATE_PDF_GOLDEN";

    /// <summary>
    /// The variable with a folder of whole files: a missing one is written there, one that is there is compared byte for byte.
    /// </summary>
    private const string FilesVariable = "ODC_PDF_GOLDEN_FILES";

    /// <summary>
    /// Every kind of plain content.
    /// </summary>
    private const string Plain = """
        <h1>Розділ</h1><p style="text-align: justify">Їжак, ґанок, єдність, п'ять і пʼять: №&nbsp;1 — «лапки», 100&nbsp;%. Просимо розглянути нашу пропозицію щодо постачання обладнання для навчальних кабінетів і повідомити про своє рішення у встановлений строк.</p>
        <h2>Підрозділ</h2><p style="text-align: center"><strong>жирний</strong> <em>похилий</em> <u>підкреслений</u> <strong><em><u>усе</u></em></strong></p>
        <h3>Пункт</h3><p style="text-align: right">праворуч<br>другий рядок</p>
        """;

    /// <summary>
    /// Lists, one inside another.
    /// </summary>
    private const string Lists = """
        <ul><li><p>перший</p><ul><li><p>вкладений</p></li></ul></li><li><p>другий</p></li></ul>
        <ol start="3"><li><p>третій</p></li><li><p>четвертий, такий довгий, що не вміщується в одному рядку сторінки, тому переходить на другий рядок під собою</p></li></ol>
        """;

    /// <summary>
    /// The table with a joined cell.
    /// </summary>
    private const string Table = """
        <table><tbody><tr><th><p>Назва</p></th><th><p>Сума</p></th></tr><tr><td colspan="2"><p>Разом</p></td></tr><tr><td><p>А</p></td><td><p>1</p></td></tr></tbody></table><p></p>
        """;

    /// <summary>
    /// The letterhead of an order.
    /// </summary>
    private static readonly LetterheadText Order = new(
        LetterheadLayout.Centered,
        IsLetter: false,
        "МІНІСТЕРСТВО",
        "Назва організації",
        "НО",
        "Відділ кадрів",
        string.Empty,
        "Наказ",
        "Київ",
        HasRegistration: true,
        HasHeading: true,
        [],
        null,
        [new LetterheadSigner("Директор", "Ірина КОВАЛЬ")],
        string.Empty);

    /// <summary>
    /// The letterhead of a letter.
    /// </summary>
    private static readonly LetterheadText Letter = Order with
    {
        Layout = LetterheadLayout.Cornered,
        IsLetter = true,
        Details = "вул. Садова, 1\nкод ЄДРПОУ 12345678",
        Kind = string.Empty,
        Addressees = ["Міністерство освіти", "Іванові ПЕТРЕНКУ"],
        Reference = new LetterheadReference("17/3", "01.12.2026"),
        Executor = "Олена Шевченко, 0441234567",
    };

    [Fact]
    public void The_files_of_organizations_have_not_changed()
    {
        var path = Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "fixtures", "text-document", "golden.txt");
        var actual = string.Concat(Samples().Select(static s => string.Create(CultureInfo.InvariantCulture, $"{s.Name} {ContentDigest(Write(s.Document))}\n")));
        if (Environment.GetEnvironmentVariable(Switch) == "1")
        {
            File.WriteAllText(path, actual);
        }

        Assert.True(File.Exists(path), $"Write it with {Switch}=1.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), actual);
    }

    [Fact]
    public void The_files_are_the_same_byte_for_byte_beside_those_written_earlier_on_this_machine()
    {
        // The compression differs between machines and versions of the runtime, so whole files are compared only on request.
        var folder = Environment.GetEnvironmentVariable(FilesVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder), $"{FilesVariable} names no folder.");
        _ = Directory.CreateDirectory(folder);

        foreach (var (name, document) in Samples())
        {
            var path = Path.Combine(folder, $"{name}.pdf");
            var pdf = Write(document);
            if (File.Exists(path))
            {
                Assert.True(File.ReadAllBytes(path).AsSpan().SequenceEqual(pdf), $"{name}.pdf is another file now.");
            }
            else
            {
                File.WriteAllBytes(path, pdf);
            }
        }
    }

    /// <summary>
    /// The samples.
    /// </summary>
    /// <returns>Their names and texts.</returns>
    private static IEnumerable<(string Name, TextDocument Document)> Samples()
    {
        var rows = string.Concat(Enumerable.Range(1, 90).Select(static i => $"<tr><td><p>Рядок {i}</p></td><td><p>Довший текст комірки, що займає в ній кілька рядків, номер {i}</p></td></tr>"));
        var paragraphs = string.Concat(Enumerable.Repeat("<p style=\"text-align: justify\">Рядок довгого документа, якого вистачить на кілька сторінок, бо він повторюється багато разів поспіль.</p>", 120));
        yield return ("plain", Sample(Plain));
        yield return ("lists", Sample(Lists));
        yield return ("table", Sample(Table));
        yield return ("long-table", Sample($"<table><tbody>{rows}</tbody></table>"));
        yield return ("pages", Sample(paragraphs));
        yield return ("empty", new TextDocument("Назва", string.Empty, null, string.Empty, string.Empty));
        yield return ("letterhead-order", Sample(Plain + Lists + Table, Order));
        yield return ("letterhead-letter", Sample(paragraphs, Letter));
        yield return ("letterhead-blanks", new TextDocument("Про постачання", string.Empty, null, "Організація", Plain, Letter with { Reference = new LetterheadReference(string.Empty, string.Empty) }));
    }

    /// <summary>
    /// A registered document.
    /// </summary>
    /// <param name="html">The text.</param>
    /// <param name="letterhead">The letterhead.</param>
    /// <returns>The document.</returns>
    private static TextDocument Sample(string html, LetterheadText? letterhead = null)
        => new("Наказ про відпустки", "2026/000001", new DateOnly(2026, 12, 25), "Організація", html.ReplaceLineEndings("\n"), letterhead);

    /// <summary>
    /// Writes a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The PDF.</returns>
    private static byte[] Write(TextDocument document) => TextDocumentPdf.Write(document, PdfFonts.Embedded);

    /// <summary>
    /// The SHA-256 of a file with its streams unpacked and without what only their packed sizes decide: the lengths and the
    /// cross-reference table. So the digest says what the file holds, on every machine alike.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The hexadecimal digits.</returns>
    private static string ContentDigest(byte[] pdf)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var text = Encoding.Latin1.GetString(pdf);
        var at = 0;
        while (Packed().Match(text, at) is { Success: true } match)
        {
            hash.AppendData(pdf.AsSpan(at, match.Index - at));
            hash.AppendData(Encoding.Latin1.GetBytes(match.Groups["entries"].Value));
            var start = match.Index + match.Length;
            var length = int.Parse(match.Groups["length"].ValueSpan, CultureInfo.InvariantCulture);
            using var content = new ZLibStream(new MemoryStream(pdf, start, length), CompressionMode.Decompress);
            using var plain = new MemoryStream();
            content.CopyTo(plain);
            hash.AppendData(plain.GetBuffer().AsSpan(0, (int)plain.Length));
            at = start + length;
        }

        var table = text.IndexOf("\nxref\n", at, StringComparison.Ordinal);
        var trailer = text.IndexOf("trailer\n", table, StringComparison.Ordinal);
        var end = text.IndexOf("startxref\n", trailer, StringComparison.Ordinal);
        hash.AppendData(pdf.AsSpan(at, table - at));
        hash.AppendData(pdf.AsSpan(trailer, end - trailer));
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// The head of a compressed stream.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"<< /Length (?<length>\d+) /Filter /FlateDecode (?<entries>[^\n]*) >>\nstream\n", RegexOptions.ExplicitCapture)]
    private static partial Regex Packed();
}
