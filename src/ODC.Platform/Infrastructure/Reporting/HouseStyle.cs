using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The look of every file the cabinet makes, in one place: the shades, the sizes, the margins, the mark and the icons. It has
/// no parameters on purpose — nobody chooses another look or switches this one off (ADR 0012).
/// </summary>
internal static class HouseStyle
{
    /// <summary>
    /// The version of the look, written into the files: raise it with a change of the layout.
    /// </summary>
    public const string Version = "report-1";

    /// <summary>
    /// The font of the cabinet.
    /// </summary>
    public const string Font = "Manrope";

    /// <summary>
    /// The points of a millimetre.
    /// </summary>
    public const double Millimetre = 72 / 25.4;

    /// <summary>
    /// The shorter side of an A4 page in points.
    /// </summary>
    public const double PageShort = 595.276;

    /// <summary>
    /// The longer side of an A4 page.
    /// </summary>
    public const double PageLong = 841.89;

    /// <summary>
    /// The margins at the left and at the right.
    /// </summary>
    public const double Side = 15 * Millimetre;

    /// <summary>
    /// Where the head of a page begins.
    /// </summary>
    public const double HeadTop = 11 * Millimetre;

    /// <summary>
    /// The side of the mark in the head of a page.
    /// </summary>
    public const double MarkSize = 24;

    /// <summary>
    /// Where the line under the head of a page runs.
    /// </summary>
    public const double HeadLine = HeadTop + MarkSize + 8;

    /// <summary>
    /// Where the content of a page begins.
    /// </summary>
    public const double BodyTop = HeadLine + 16;

    /// <summary>
    /// How much of a page is left under its content.
    /// </summary>
    public const double Foot = 17 * Millimetre;

    /// <summary>
    /// The thickness of a hairline.
    /// </summary>
    public const double Hairline = 0.6;

    /// <summary>
    /// The size of the title.
    /// </summary>
    public const double TitleSize = 18;

    /// <summary>
    /// The size of what the file is about, under the title.
    /// </summary>
    public const double SubjectSize = 11.5;

    /// <summary>
    /// The size of a heading.
    /// </summary>
    public const double HeadingSize = 12.5;

    /// <summary>
    /// The size of the text of a sheet.
    /// </summary>
    public const double BodySize = 10;

    /// <summary>
    /// The size of a table inside a sheet.
    /// </summary>
    public const double GridSize = 9;

    /// <summary>
    /// The size of a register.
    /// </summary>
    public const double RegisterSize = 8.5;

    /// <summary>
    /// The size of explanations and of the names of facts.
    /// </summary>
    public const double SmallSize = 8.5;

    /// <summary>
    /// The size of the head and the foot of a page.
    /// </summary>
    public const double EdgeSize = 7.5;

    /// <summary>
    /// The space between a side of a cell and its text.
    /// </summary>
    public const double CellSide = 5;

    /// <summary>
    /// The space above and below the text of a cell.
    /// </summary>
    public const double CellEdge = 3.5;

    /// <summary>
    /// The space between the parts of a sheet.
    /// </summary>
    public const double Gap = 12;

    /// <summary>
    /// The radius of a panel's corners.
    /// </summary>
    public const double Radius = 8;

    /// <summary>
    /// The side of the QR code.
    /// </summary>
    public const double CodeSize = 92;

    /// <summary>
    /// The side of the square the mark is drawn in, as in <c>favicon.svg</c>.
    /// </summary>
    public const double MarkGrid = 64;

    /// <summary>
    /// The side of the square an icon is drawn in.
    /// </summary>
    public const double IconGrid = 24;

    /// <summary>
    /// The side of an icon on paper.
    /// </summary>
    public const double IconSize = 10.5;

    /// <summary>
    /// The black of the mark, of the headings of tables and of frames.
    /// </summary>
    public static readonly ReportShade Black = new(0);

    /// <summary>
    /// The shade of text.
    /// </summary>
    public static readonly ReportShade Ink = new(0x11);

    /// <summary>
    /// The shade of explanations and of the names of facts.
    /// </summary>
    public static readonly ReportShade Muted = new(0x55);

    /// <summary>
    /// The shade of hairlines.
    /// </summary>
    public static readonly ReportShade Line = new(0xE2);

    /// <summary>
    /// The shade of the panel with the facts.
    /// </summary>
    public static readonly ReportShade Panel = new(0xF5);

    /// <summary>
    /// White.
    /// </summary>
    public static readonly ReportShade White = new(0xFF);

    /// <summary>
    /// The size of the letter of the mark in the square of 64, as in <c>favicon.svg</c>.
    /// </summary>
    private const double LetterSize = 34;

    /// <summary>
    /// How many units of the font its size has.
    /// </summary>
    private const double UnitsPerSize = 2000;

    /// <summary>
    /// The height of a capital letter in the units of the font.
    /// </summary>
    private const double CapHeight = 1440;

    /// <summary>
    /// The outline of «К» of Manrope Bold in the units of the font (the vertical axis goes up).
    /// </summary>
    private const string LetterK = "140 0 m 140 1440 l 381 1440 l 381 772 l 956 1440 l 1252 1440 l 633 734 l 1294 0 l 988 0 l 381 672 l 381 0 l h";

    /// <summary>
    /// The outline of “C” of Manrope Bold.
    /// </summary>
    private const string LetterC = "749 -30 m 605 -30 481.7 1.5 379 64.5 c 276.3 127.5 197.5 215.3 142.5 328 c 87.5 440.7 60 571.3 60 720 c 60 868.7 87.5 999.3 142.5 1112 c 197.5 1224.7 276.3 1312.5 379 1375.5 c 481.7 1438.5 605 1470 749 1470 c 915 1470 1053.3 1428.5 1164 1345.5 c 1274.7 1262.5 1352.3 1150.7 1397 1010 c 1154 943 l 1126 1037 1078.3 1110.5 1011 1163.5 c 943.7 1216.5 856.3 1243 749 1243 c 652.3 1243 571.8 1221.3 507.5 1178 c 443.2 1134.7 394.8 1073.8 362.5 995.5 c 330.2 917.2 313.7 825.3 313 720 c 313 614.7 329.2 522.8 361.5 444.5 c 393.8 366.2 442.3 305.3 507 262 c 571.7 218.7 652.3 197 749 197 c 856.3 197 943.7 223.7 1011 277 c 1078.3 330.3 1126 403.7 1154 497 c 1397 430 l 1352.3 289.3 1274.7 177.5 1164 94.5 c 1053.3 11.5 915 -30 749 -30 c h";

    /// <summary>
    /// Gets the name of the cabinet.
    /// </summary>
    public static string CabinetName => Texts.T("Кабінет організаційних документів");

    /// <summary>
    /// The letter of the mark in the language of the reader, in the middle of the square of 64.
    /// </summary>
    /// <returns>The outline, its scale and the lower left corner of the letter from the upper left corner of the square.</returns>
    public static (string Path, double Scale, double Left, double Baseline) Letter()
    {
        var isEnglish = Languages.Current == Languages.English;
        const double Scale = LetterSize / UnitsPerSize;

        // The middle of the letter's own outline stands in the middle of the square, not that of its advance width.
        var middle = isEnglish ? (60 + 1397) / 2d : (140 + 1294) / 2d;
        return (isEnglish ? LetterC : LetterK, Scale, (MarkGrid / 2) - (middle * Scale), (MarkGrid + (CapHeight * Scale)) / 2);
    }

    /// <summary>
    /// The icon of a tone in the style of Lucide: strokes two units wide with round ends in a square of 24 (the vertical axis
    /// goes down).
    /// </summary>
    /// <param name="tone">The tone.</param>
    /// <returns>The strokes, or a filled shape.</returns>
    public static (string Path, bool IsFilled) IconOf(ReportTone tone) => tone switch
    {
        ReportTone.Done => ("20 6 m 9 17 l 4 12 l S", false),
        ReportTone.Waiting => ("22 12 m 22 17.523 17.523 22 12 22 c 6.477 22 2 17.523 2 12 c 2 6.477 6.477 2 12 2 c 17.523 2 22 6.477 22 12 c h S 12 6 m 12 12 l 16 14 l S", false),
        ReportTone.Refused => ("18 6 m 6 18 l S 6 6 m 18 18 l S", false),
        ReportTone.Warning => ("21.73 18 m 13.73 4 l 12.966 2.663 11.014 2.663 10.25 4 c 2.25 18 l 1.486 19.337 2.46 21 4 21 c 20 21 l 21.54 21 22.494 19.337 21.73 18 c h S 12 9 m 12 13 l S 12 17 m 12.01 17 l S", false),
        _ => ("16 12 m 16 14.209 14.209 16 12 16 c 9.791 16 8 14.209 8 12 c 8 9.791 9.791 8 12 8 c 14.209 8 16 9.791 16 12 c h f", true),
    };
}
