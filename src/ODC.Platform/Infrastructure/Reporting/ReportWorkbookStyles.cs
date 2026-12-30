using System.Globalization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The styles of a workbook: their numbers, by which the cells name them, and the part that describes them.
/// </summary>
internal static class ReportWorkbookStyles
{
    /// <summary>
    /// The heading of a column.
    /// </summary>
    public const int Heading = 1;

    /// <summary>
    /// The heading of a column of numbers.
    /// </summary>
    public const int NumericHeading = 2;

    /// <summary>
    /// A text that takes several lines.
    /// </summary>
    public const int Text = 3;

    /// <summary>
    /// A number of a document, a phone, a code.
    /// </summary>
    public const int Code = 4;

    /// <summary>
    /// A whole number.
    /// </summary>
    public const int Number = 5;

    /// <summary>
    /// An amount of money.
    /// </summary>
    public const int Money = 6;

    /// <summary>
    /// A day.
    /// </summary>
    public const int Day = 7;

    /// <summary>
    /// A moment.
    /// </summary>
    public const int Moment = 8;

    /// <summary>
    /// Any other number, shown as it is.
    /// </summary>
    public const int Fraction = 9;

    /// <summary>
    /// The name of the cabinet on the second sheet.
    /// </summary>
    public const int Cabinet = 10;

    /// <summary>
    /// The title on the second sheet.
    /// </summary>
    public const int Title = 11;

    /// <summary>
    /// The name of a fact.
    /// </summary>
    public const int FactName = 12;

    /// <summary>
    /// The value of a fact.
    /// </summary>
    public const int FactValue = 13;

    /// <summary>
    /// The part with the styles. The family of the font names what a program takes when it has no Manrope.
    /// </summary>
    /// <returns>The XML.</returns>
    public static string Part()
    {
        var line = HouseStyle.Line.Argb;
        var borders = string.Concat(((string[])["left", "right", "top", "bottom"]).Select(side => $"<{side} style=\"thin\"><color rgb=\"{line}\"/></{side}>"));
        return $"""
            <?xml version="1.0" encoding="utf-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
            <numFmts count="2"><numFmt numFmtId="164" formatCode="dd.mm.yyyy"/><numFmt numFmtId="165" formatCode="dd.mm.yyyy hh:mm"/></numFmts>
            <fonts count="5">{Font(10, HouseStyle.Ink)}{Font(10, HouseStyle.White, isBold: true)}{Font(11, HouseStyle.Ink, isBold: true)}{Font(16, HouseStyle.Ink, isBold: true)}{Font(10, HouseStyle.Muted)}</fonts>
            <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="{HouseStyle.Black.Argb}"/><bgColor indexed="64"/></patternFill></fill></fills>
            <borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border>{borders}<diagonal/></border></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
            <cellXfs count="14">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            {Cell(49, "vertical=\"center\" wrapText=\"1\"", font: 1, fill: 2)}
            {Cell(49, "horizontal=\"right\" vertical=\"center\" wrapText=\"1\"", font: 1, fill: 2)}
            {Cell(49, "vertical=\"top\" wrapText=\"1\"")}
            {Cell(49, "vertical=\"top\"")}
            {Cell(1, "vertical=\"top\"")}
            {Cell(4, "vertical=\"top\"")}
            {Cell(164, "horizontal=\"left\" vertical=\"top\"")}
            {Cell(165, "horizontal=\"left\" vertical=\"top\"")}
            {Cell(0, "horizontal=\"right\" vertical=\"top\"")}
            {Cell(49, "vertical=\"center\"", font: 2, border: 0)}
            {Cell(49, "vertical=\"top\" wrapText=\"1\"", font: 3, border: 0)}
            {Cell(49, "vertical=\"top\" wrapText=\"1\"", font: 4, border: 0)}
            {Cell(49, "vertical=\"top\" wrapText=\"1\"", border: 0)}
            </cellXfs>
            <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """;
    }

    /// <summary>
    /// Describes a font.
    /// </summary>
    /// <param name="size">Its size.</param>
    /// <param name="shade">Its shade.</param>
    /// <param name="isBold">Whether it is bold.</param>
    /// <returns>The XML.</returns>
    private static string Font(int size, ReportShade shade, bool isBold = false)
        => string.Create(CultureInfo.InvariantCulture, $"<font>{(isBold ? "<b/>" : string.Empty)}<sz val=\"{size}\"/><color rgb=\"{shade.Argb}\"/><name val=\"{HouseStyle.Font}\"/><family val=\"2\"/></font>");

    /// <summary>
    /// Describes the style of a cell.
    /// </summary>
    /// <param name="format">The number format.</param>
    /// <param name="alignment">Where the content stands.</param>
    /// <param name="font">The number of the font.</param>
    /// <param name="fill">The number of the fill.</param>
    /// <param name="border">The number of the border.</param>
    /// <returns>The XML.</returns>
    private static string Cell(int format, string alignment, int font = 0, int fill = 0, int border = 1)
        => string.Create(CultureInfo.InvariantCulture, $"<xf numFmtId=\"{format}\" fontId=\"{font}\" fillId=\"{fill}\" borderId=\"{border}\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment {alignment}/></xf>");
}
