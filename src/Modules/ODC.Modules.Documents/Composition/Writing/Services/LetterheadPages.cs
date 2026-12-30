using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Platform.Infrastructure.Pdf;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Lays a document on a letterhead: the names, the date and the index, the addressee, the heading, the text, the signatures
/// and who prepared it, where the layout of ДСТУ 4163:2020 has them.
/// </summary>
/// <param name="pages">The pages.</param>
/// <param name="breaker">Breaks the texts into lines.</param>
internal sealed class LetterheadPages(PageWriter pages, LineBreaker breaker)
{
    /// <summary>
    /// The width of the names in the corner.
    /// </summary>
    public const double CornerWidth = 73 * PageWriter.Millimetre;

    /// <summary>
    /// Where the addressee begins, from the left margin.
    /// </summary>
    public const double AddresseeLeft = 92 * PageWriter.Millimetre;

    /// <summary>
    /// Where the name of a signer begins, from the left margin.
    /// </summary>
    public const double SignerLeft = 125 * PageWriter.Millimetre;

    /// <summary>
    /// The indent of the first line of a paragraph.
    /// </summary>
    public const double FirstIndent = 12.5 * PageWriter.Millimetre;

    /// <summary>
    /// The size of the organization's name.
    /// </summary>
    public const double NameSize = 14;

    /// <summary>
    /// The size of the name of the kind of document.
    /// </summary>
    public const double KindSize = 16;

    /// <summary>
    /// The size of the reference data and of the line about who prepared the letter.
    /// </summary>
    public const double SmallSize = 9;

    /// <summary>
    /// The width of the position of a signer.
    /// </summary>
    private const double PositionWidth = 80 * PageWriter.Millimetre;

    /// <summary>
    /// The width of the heading under names in the middle.
    /// </summary>
    private const double HeadingWidth = 100 * PageWriter.Millimetre;

    /// <summary>
    /// The width of each of the three places of the line with the date, the place and the index.
    /// </summary>
    private const double ThirdWidth = 55 * PageWriter.Millimetre;

    /// <summary>
    /// The space between the parts of the document.
    /// </summary>
    private const double Gap = 14;

    /// <summary>
    /// How many spaces the blank of a date is ruled over.
    /// </summary>
    private const int DayBlank = 20;

    /// <summary>
    /// How many spaces the blank of a number is ruled over.
    /// </summary>
    private const int NumberBlank = 16;

    /// <summary>
    /// Lays the whole document.
    /// </summary>
    /// <param name="document">The text and what is printed around it.</param>
    /// <param name="head">What the letterhead prints.</param>
    public void Lay(TextDocument document, LetterheadText head)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(head);
        if (head.Layout == LetterheadLayout.Cornered)
        {
            LayCorner(document, head);
        }
        else
        {
            LayCentre(document, head);
        }

        if (head.HasHeading)
        {
            pages.Skip(Gap);
            var width = head.Layout == LetterheadLayout.Cornered ? CornerWidth : HeadingWidth;
            pages.LayColumns([new LaidColumn(0, Text(document.Title, width, TextAlignment.Left, LineBreaker.BodySize, TextStyle.Bold))]);
        }

        pages.Skip(Gap);
        pages.Lay(TextDocumentReader.Read(document.Html), FirstIndent);
        foreach (var signer in head.Signers)
        {
            pages.Skip(2 * Gap);
            pages.LayColumns(
            [
                new LaidColumn(0, Text(signer.Position, PositionWidth, TextAlignment.Left)),
                new LaidColumn(SignerLeft, Text(signer.Name, PageWriter.Room - SignerLeft, TextAlignment.Left), IsAtBottom: true),
            ]);
        }

        if (head.Executor.Length > 0)
        {
            pages.LayAtBottom(Text(head.Executor, CornerWidth, TextAlignment.Left, SmallSize), Gap);
        }

        pages.NumberFromSecond();
    }

    /// <summary>
    /// A known text, or a ruled blank to write it in by hand.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="length">How many spaces the blank takes.</param>
    /// <returns>The span.</returns>
    private static TextSpan OrBlank(string text, int length)
        => text.Length > 0 ? new TextSpan(text, TextStyle.None) : new TextSpan(new string('\u00a0', length), TextStyle.Underline);

    /// <summary>
    /// The registration number, or its blank.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The spans.</returns>
    private static TextSpan[] NumberOf(TextDocument document) => [new TextSpan("№\u00a0", TextStyle.None), OrBlank(document.Number, NumberBlank)];

    /// <summary>
    /// The date in digits and the registration number on one line, or their blanks.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The spans.</returns>
    private static TextSpan[] RegistrationOf(TextDocument document)
        => [OrBlank(document.Day is { } day ? UkrainianDates.Short(day) : string.Empty, DayBlank), new TextSpan(" ", TextStyle.None), .. NumberOf(document)];

    /// <summary>
    /// Lays the names in the left corner with the date, the index and the place under them, and the addressee at the right.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="head">What the letterhead prints.</param>
    private void LayCorner(TextDocument document, LetterheadText head)
    {
        var corner = Names(head, CornerWidth);
        corner.AddRange(Registration(document, head));
        if (!head.IsLetter)
        {
            corner.AddRange(Text(head.Place, CornerWidth, TextAlignment.Center, before: Gap / 2));
        }

        pages.LayColumns([new LaidColumn(0, corner), new LaidColumn(AddresseeLeft, Addressees(head))]);
    }

    /// <summary>
    /// Lays the names in the middle and under them the date, the place and the index on one line; in a letter the date and
    /// the index stand at the left of the addressee.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="head">What the letterhead prints.</param>
    private void LayCentre(TextDocument document, LetterheadText head)
    {
        pages.LayColumns([new LaidColumn(0, Names(head, PageWriter.Room))]);
        pages.Skip(Gap);
        if (head.IsLetter)
        {
            pages.LayColumns([new LaidColumn(0, Registration(document, head)), new LaidColumn(AddresseeLeft, Addressees(head))]);
            return;
        }

        List<LaidLine> day = [];
        List<LaidLine> number = [];
        if (head.HasRegistration)
        {
            day = Break([OrBlank(document.Day is { } known ? UkrainianDates.Long(known) : string.Empty, DayBlank)], ThirdWidth, TextAlignment.Left);
            number = Break(NumberOf(document), ThirdWidth, TextAlignment.Right);
        }

        pages.LayColumns(
        [
            new LaidColumn(0, day),
            new LaidColumn((PageWriter.Room - ThirdWidth) / 2, Text(head.Place, ThirdWidth, TextAlignment.Center)),
            new LaidColumn(PageWriter.Room - ThirdWidth, number),
        ]);
        if (head.Addressees.Count > 0)
        {
            pages.Skip(Gap);
            pages.LayColumns([new LaidColumn(AddresseeLeft, Addressees(head))]);
        }
    }

    /// <summary>
    /// The names of the letterhead one under another with the reference data of a letter or the name of the kind.
    /// </summary>
    /// <param name="head">What the letterhead prints.</param>
    /// <param name="width">The width of their place.</param>
    /// <returns>The lines, each in the middle of the place.</returns>
    private List<LaidLine> Names(LetterheadText head, double width) =>
    [
        .. Text(head.HigherBody, width, TextAlignment.Center),
        .. Text(head.Organization, width, TextAlignment.Center, NameSize, TextStyle.Bold),
        .. Text(head.ShortName.Length > 0 ? $"({head.ShortName})" : string.Empty, width, TextAlignment.Center),
        .. Text(head.Unit, width, TextAlignment.Center),
        .. Text(head.Details, width, TextAlignment.Center, SmallSize),
        .. Text(head.Kind.ToUpperInvariant(), width, TextAlignment.Center, KindSize, TextStyle.Bold, Gap),
    ];

    /// <summary>
    /// The date with the index, and under them the document a letter answers.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="head">What the letterhead prints.</param>
    /// <returns>The lines.</returns>
    private List<LaidLine> Registration(TextDocument document, LetterheadText head)
    {
        List<LaidLine> lines = [];
        if (head.HasRegistration)
        {
            lines.AddRange(Break(RegistrationOf(document), CornerWidth, TextAlignment.Left, before: Gap));
        }

        if (head is { IsLetter: true, Reference: { } answered })
        {
            TextSpan[] reference =
            [
                new TextSpan("На\u00a0№\u00a0", TextStyle.None),
                OrBlank(answered.Number, NumberBlank),
                new TextSpan(" від\u00a0", TextStyle.None),
                OrBlank(answered.Day, NumberBlank),
            ];
            lines.AddRange(Break(reference, CornerWidth, TextAlignment.Left));
        }

        return lines;
    }

    /// <summary>
    /// The addressees one under another.
    /// </summary>
    /// <param name="head">What the letterhead prints.</param>
    /// <returns>The lines.</returns>
    private List<LaidLine> Addressees(LetterheadText head)
    {
        List<LaidLine> lines = [];
        foreach (var addressee in head.Addressees)
        {
            lines.AddRange(Text(addressee, PageWriter.Room - AddresseeLeft, TextAlignment.Left, before: Gap));
        }

        return lines;
    }

    /// <summary>
    /// Breaks a text of one style.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="room">The width of its place.</param>
    /// <param name="alignment">Where its lines stand.</param>
    /// <param name="size">The size.</param>
    /// <param name="style">The style.</param>
    /// <param name="before">The space above it.</param>
    /// <returns>The lines, none for an empty text.</returns>
    private List<LaidLine> Text(string text, double room, TextAlignment alignment, double size = LineBreaker.BodySize, TextStyle style = TextStyle.None, double before = 2)
        => text.Length == 0 ? [] : Break([new TextSpan(text, style)], room, alignment, size, before);

    /// <summary>
    /// Breaks spans into the lines of a place.
    /// </summary>
    /// <param name="spans">The spans.</param>
    /// <param name="room">The width of the place.</param>
    /// <param name="alignment">Where the lines stand.</param>
    /// <param name="size">The size of the text.</param>
    /// <param name="before">The space above the first line.</param>
    /// <returns>The broken lines.</returns>
    private List<LaidLine> Break(TextSpan[] spans, double room, TextAlignment alignment, double size = LineBreaker.BodySize, double before = 2)
    {
        var lines = breaker.Break(new TextParagraph(spans, alignment, 0, 0, null), room, size / LineBreaker.BodySize);
        lines[0] = lines[0] with { Before = before };
        return lines;
    }
}
