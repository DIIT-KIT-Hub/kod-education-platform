using ODC.Modules.Documents.Composition.Writing.Services;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Modules.Documents.UnitTests.Letterheads;

/// <summary>
/// Where a letterhead puts what it prints: the margins, both layouts, the page numbers, the blanks and long names. The
/// places are in points from the lower left corner of an A4 page.
/// </summary>
public sealed class LetterheadPagesTests
{
    /// <summary>
    /// The points of a millimetre.
    /// </summary>
    private const double Millimetre = 72 / 25.4;

    /// <summary>
    /// The left margin: 30 mm.
    /// </summary>
    private const double Left = 30 * Millimetre;

    /// <summary>
    /// The right side of the text: 10 mm from the edge.
    /// </summary>
    private const double Right = 595.276 - (10 * Millimetre);

    /// <summary>
    /// The upper side of the text: 20 mm from the edge.
    /// </summary>
    private const double Top = 841.89 - (20 * Millimetre);

    /// <summary>
    /// The lower side of the text.
    /// </summary>
    private const double Bottom = 20 * Millimetre;

    /// <summary>
    /// A paragraph of several lines.
    /// </summary>
    private const string Paragraph = "<p style=\"text-align: justify\">Просимо розглянути нашу пропозицію щодо постачання обладнання для навчальних кабінетів і повідомити про своє рішення у встановлений строк.</p>";

    /// <summary>
    /// The names an order's letterhead prints in its middle, from the top.
    /// </summary>
    private static readonly string[] OrderNames = ["МІНІСТЕРСТВО", "Назва організації", "(НО)", "Відділ кадрів", "НАКАЗ"];

    /// <summary>
    /// An order on a general letterhead.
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
    /// A letter with its names in the corner.
    /// </summary>
    private static readonly LetterheadText Letter = Order with
    {
        Layout = LetterheadLayout.Cornered,
        IsLetter = true,
        Details = "вул. Садова, 1\nкод ЄДРПОУ 12345678",
        Kind = string.Empty,
        Place = string.Empty,
        Addressees = ["Назва установи"],
        Reference = new LetterheadReference("45/7", "19.10.2026"),
        Executor = "Коваль Ірина",
    };

    [Fact]
    public void In_the_middle_the_names_stand_over_the_date_the_place_and_the_index()
    {
        var texts = PlacedTexts.Read(Write(Order));
        const double Middle = (Left + Right) / 2;

        var names = OrderNames.Select(name => Of(texts, name)).ToList();
        Assert.All(names, name => Assert.Equal(Middle, name.Middle, 0.1));
        Assert.Equal(names.OrderByDescending(static n => n.Y), names);
        Assert.Equal(Top - (12 * 1.08), names[0].Y, 0.1);
        Assert.Equal((true, 14.0), (names[1].IsBold, names[1].Size));

        var day = Of(texts, "25 грудня 2026 року");
        var place = Of(texts, "Київ");
        var number = Of(texts, "№ 2026/000001");
        Assert.Equal(Left, day.X, 0.1);
        Assert.Equal(Middle, place.Middle, 0.1);
        Assert.Equal(Right, number.X + number.Width, 0.1);
        Assert.Equal((day.Y, day.Y), (place.Y, number.Y));
    }

    [Fact]
    public void In_the_corner_the_names_and_the_index_leave_the_right_side_to_the_addressee()
    {
        var texts = PlacedTexts.Read(Write(Letter));
        const double Middle = Left + (73 * Millimetre / 2);

        string[] names = ["МІНІСТЕРСТВО", "Назва організації", "код ЄДРПОУ 12345678"];
        Assert.All(names, name => Assert.Equal(Middle, Of(texts, name).Middle, 0.1));
        Assert.Equal(Left, Of(texts, "25.12.2026 № 2026/000001").X, 0.1);
        Assert.Equal(Left, Of(texts, "На № 45/7 від 19.10.2026").X, 0.1);
        var addressee = Of(texts, "Назва установи");
        Assert.Equal(Left + (92 * Millimetre), addressee.X, 0.1);
        Assert.Equal(Of(texts, "МІНІСТЕРСТВО").Y, addressee.Y, 0.1);
        Assert.DoesNotContain(texts, static t => t.Text == "Київ");
    }

    [Fact]
    public void Under_the_text_stand_the_signer_and_at_the_very_bottom_who_prepared_the_letter()
    {
        var texts = PlacedTexts.Read(Write(Letter));

        var position = Of(texts, "Директор");
        var name = Of(texts, "Ірина КОВАЛЬ");
        Assert.Equal(Left, position.X, 0.1);
        Assert.Equal(position.Y, name.Y, 0.1);
        Assert.Equal(Left + (125 * Millimetre), name.X, 0.1);

        var executor = Of(texts, "Коваль Ірина");
        Assert.Equal((9.0, texts.Min(static t => t.Y)), (executor.Size, executor.Y));
        Assert.InRange(executor.Y, Bottom, Bottom + 9);
    }

    [Fact]
    public void The_first_line_of_a_paragraph_is_indented()
    {
        var lines = PlacedTexts.Read(Write(Order)).SkipWhile(static t => !t.Text.StartsWith("Просимо", StringComparison.Ordinal)).Take(2).ToList();

        Assert.Equal(Left + (12.5 * Millimetre), lines[0].X, 0.1);
        Assert.Equal(Left, lines[1].X, 0.1);
        Assert.All(lines, static l => Assert.Equal(12, l.Size));
    }

    [Theory]
    [InlineData(LetterheadLayout.Centered, true)]
    [InlineData(LetterheadLayout.Centered, false)]
    [InlineData(LetterheadLayout.Cornered, true)]
    [InlineData(LetterheadLayout.Cornered, false)]
    public void Everything_stays_within_the_margins_and_pages_are_numbered_from_the_second(LetterheadLayout layout, bool isLetter)
    {
        var texts = PlacedTexts.Read(Write((isLetter ? Letter : Order) with { Layout = layout }, string.Concat(Enumerable.Repeat(Paragraph, 60))));
        var numbers = texts.FindAll(static t => t.Y > Top);

        Assert.True(texts[^1].Page > 2);
        Assert.Equal(Enumerable.Range(2, texts.Max(static t => t.Page) - 1).Select(static p => (p, $"{p}")), numbers.Select(static n => (n.Page, n.Text)));
        Assert.All(numbers, static n => Assert.Equal((Left + Right) / 2, n.Middle, 0.1));
        Assert.All(texts.Except(numbers), static t =>
        {
            Assert.InRange(t.X, Left - 0.1, Right);
            Assert.InRange(t.X + t.Width, Left, Right + 0.1);
            Assert.InRange(t.Y, Bottom, Top);
        });
    }

    [Theory]
    [InlineData(LetterheadLayout.Centered, 170)]
    [InlineData(LetterheadLayout.Cornered, 73)]
    public void A_long_name_wraps_within_its_place(LetterheadLayout layout, double width)
    {
        var words = string.Join(' ', Enumerable.Repeat("Комунальний", 24));
        var lines = PlacedTexts.Read(Write(Order with { Layout = layout, Organization = words })).FindAll(static t => t.Text.StartsWith("Комунальний", StringComparison.Ordinal));

        Assert.True(lines.Count > 3);
        Assert.Equal(24, lines.Sum(static l => l.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
        Assert.All(lines, l => Assert.InRange(l.Width, 1, (width * Millimetre) + 0.1));
    }

    [Fact]
    public void What_is_not_known_yet_leaves_a_ruled_blank()
    {
        var known = Write(Letter);
        var blank = Write(Letter with { Reference = new LetterheadReference(string.Empty, string.Empty) }, Paragraph, isRegistered: false);

        Assert.Equal(0, PlacedTexts.UnderlinesOf(known));
        Assert.Equal(4, PlacedTexts.UnderlinesOf(blank));
        Assert.DoesNotContain(PlacedTexts.Read(blank), static t => t.Text.Contains("2026", StringComparison.Ordinal));
    }

    [Fact]
    public void The_same_document_gives_the_same_bytes_and_every_part_of_the_letterhead_counts()
    {
        Assert.Equal(Write(Letter), Write(Letter));

        var plain = Sample(null).Digest();
        LetterheadText[] others =
        [
            Letter,
            Letter with { Layout = LetterheadLayout.Centered },
            Letter with { ShortName = "ІН" },
            Letter with { Unit = "Канцелярія" },
            Letter with { Details = "вул. Нова, 2" },
            Letter with { Addressees = ["Інша установа"] },
            Letter with { Reference = null },
            Letter with { Signers = [] },
            Letter with { Executor = string.Empty },
            Letter with { HasHeading = false },
        ];
        Assert.Equal(others.Length + 1, others.Select(static o => Sample(o).Digest()).Append(plain).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(Sample(Letter).Digest(), Sample(Letter).Digest());
    }

    /// <summary>
    /// Finds the only piece with a text.
    /// </summary>
    /// <param name="texts">The pieces.</param>
    /// <param name="text">The text.</param>
    /// <returns>The piece.</returns>
    private static PlacedText Of(List<PlacedText> texts, string text) => Assert.Single(texts, t => t.Text.Trim() == text);

    /// <summary>
    /// The document on a letterhead.
    /// </summary>
    /// <param name="head">The letterhead, if any.</param>
    /// <param name="html">The body.</param>
    /// <param name="isRegistered">Whether it has its number and day.</param>
    /// <returns>The document.</returns>
    private static TextDocument Sample(LetterheadText? head, string html = Paragraph, bool isRegistered = true)
        => new("Про постачання", isRegistered ? "2026/000001" : string.Empty, isRegistered ? new DateOnly(2026, 12, 25) : null, "Організація", html, head);

    /// <summary>
    /// Writes the document on a letterhead.
    /// </summary>
    /// <param name="head">The letterhead.</param>
    /// <param name="html">The body.</param>
    /// <param name="isRegistered">Whether it has its number and day.</param>
    /// <returns>The PDF.</returns>
    private static byte[] Write(LetterheadText head, string html = Paragraph, bool isRegistered = true) => TextDocumentPdf.Write(Sample(head, html, isRegistered), PdfFonts.Embedded);
}
