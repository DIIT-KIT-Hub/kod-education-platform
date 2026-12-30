using System.Globalization;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ODC.Platform.Infrastructure.Pdf;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Reads the clean HTML of a text into paragraphs and tables. An element it does not know loses nothing but its look: the
/// text inside is kept, so nobody signs a PDF that misses words the author wrote.
/// </summary>
internal sealed class TextDocumentReader
{
    /// <summary>
    /// How deep the elements may be nested; what an editor writes is never near it.
    /// </summary>
    public const int MaxDepth = 64;

    /// <summary>
    /// How many columns a table may have.
    /// </summary>
    public const int MaxColumns = 12;

    /// <summary>
    /// The marks of the lists without numbers by their depth.
    /// </summary>
    private static readonly string[] Bullets = ["•", "–", "·"];

    /// <summary>
    /// What was read.
    /// </summary>
    private readonly List<TextBlock> _blocks = [];

    /// <summary>
    /// The text of the paragraph being read.
    /// </summary>
    private readonly List<(StringBuilder Text, TextStyle Style)> _spans = [];

    /// <summary>
    /// The mark of the list item being read, until its first paragraph takes it.
    /// </summary>
    private string? _marker;

    /// <summary>
    /// Initializes a new instance of the <see cref="TextDocumentReader"/> class.
    /// </summary>
    private TextDocumentReader()
    {
    }

    /// <summary>
    /// Reads a text.
    /// </summary>
    /// <param name="html">The clean HTML.</param>
    /// <returns>The paragraphs and the tables in their order.</returns>
    /// <exception cref="DomainException">A table is too wide, or the elements are nested too deep.</exception>
    public static IReadOnlyList<TextBlock> Read(string html)
    {
        var body = Parse(html);
        EnsureShallow(body);
        var reader = new TextDocumentReader();
        reader.ReadChildren(body, default);
        reader.EndParagraph(default);
        return reader._blocks;
    }

    /// <summary>
    /// Refuses HTML nested so deep that whatever walks it would run out of stack. It is asked before anything else reads a text
    /// somebody sent.
    /// </summary>
    /// <param name="html">The untrusted HTML.</param>
    /// <exception cref="DomainException">It is nested too deep.</exception>
    public static void EnsureShallow(string html) => EnsureShallow(Parse(html));

    /// <summary>
    /// Parses HTML; the parser keeps a stack of its own, so the depth does not matter to it.
    /// </summary>
    /// <param name="html">The HTML.</param>
    /// <returns>The body.</returns>
    private static IElement Parse(string html) => new HtmlParser().ParseDocument($"<!doctype html><html><body>{html}</body></html>").Body!;

    /// <summary>
    /// Walks the elements without recursion and refuses those nested too deep.
    /// </summary>
    /// <param name="body">The body.</param>
    private static void EnsureShallow(IElement body)
    {
        var depth = 0;
        INode? node = body;
        while (node is not null)
        {
            if (node.FirstChild is { } child)
            {
                node = child;
                if (++depth > MaxDepth)
                {
                    throw new DomainException(Texts.T("Текст документа має надто складну будову. Спростіть вкладені списки й таблиці."));
                }

                continue;
            }

            while (node is not null && node != body && node.NextSibling is null)
            {
                node = node.Parent;
                depth--;
            }

            node = node == body ? null : node?.NextSibling;
        }
    }

    /// <summary>
    /// The alignment an element asks for.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="inherited">The alignment around it.</param>
    /// <returns>The alignment.</returns>
    private static TextAlignment AlignmentOf(IElement element, TextAlignment inherited)
    {
        foreach (var declaration in (element.GetAttribute("style") ?? string.Empty).Split(';'))
        {
            var parts = declaration.Split(':');
            if (parts.Length == 2 && parts[0].Trim().Equals("text-align", StringComparison.OrdinalIgnoreCase))
            {
                return parts[1].Trim().ToLowerInvariant() switch
                {
                    "center" => TextAlignment.Center,
                    "right" or "end" => TextAlignment.Right,
                    "justify" => TextAlignment.Justify,
                    _ => TextAlignment.Left,
                };
            }
        }

        return inherited;
    }

    /// <summary>
    /// Reads a whole number of an attribute.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="least">The least number it may be.</param>
    /// <param name="most">The greatest one.</param>
    /// <returns>The number, one when there is none.</returns>
    private static int NumberOf(IElement element, string name, int least, int most)
        => int.TryParse(element.GetAttribute(name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? Math.Clamp(number, least, most) : 1;

    /// <summary>
    /// The paragraphs of a block.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>Itself, or those of a table's cells.</returns>
    private static IEnumerable<TextParagraph> Flatten(TextBlock block)
        => block is TextTable table ? table.Rows.SelectMany(static r => r).SelectMany(static c => c.Content) : [(TextParagraph)block];

    /// <summary>
    /// Reads everything inside an element.
    /// </summary>
    /// <param name="parent">The element.</param>
    /// <param name="place">Where it stands.</param>
    private void ReadChildren(INode parent, Place place)
    {
        foreach (var node in parent.ChildNodes)
        {
            if (node is IText text)
            {
                AddText(text.Data, place.Style);
            }
            else if (node is IElement element)
            {
                ReadElement(element, place);
            }
        }
    }

    /// <summary>
    /// Reads an element.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="place">What is around it.</param>
    private void ReadElement(IElement element, Place place)
    {
        switch (element.LocalName)
        {
            case "strong" or "b":
                ReadChildren(element, place with { Style = place.Style | TextStyle.Bold });
                break;
            case "em" or "i":
                ReadChildren(element, place with { Style = place.Style | TextStyle.Italic });
                break;
            case "u":
                ReadChildren(element, place with { Style = place.Style | TextStyle.Underline });
                break;
            case "br":
                Append('\n', place.Style);
                break;
            case "h1" or "h2" or "h3":
                EndParagraph(place);
                var heading = place with { Heading = element.LocalName[1] - '0', Style = place.Style | TextStyle.Bold, Alignment = AlignmentOf(element, place.Alignment) };
                ReadChildren(element, heading);
                EndParagraph(heading);
                break;
            case "p":
                EndParagraph(place);
                var paragraph = place with { Alignment = AlignmentOf(element, place.Alignment) };
                ReadChildren(element, paragraph);
                EndParagraph(paragraph, evenEmpty: true);
                break;
            case "ul" or "ol":
                EndParagraph(place);
                ReadList(element, place with { Indent = place.Indent + 1 });
                break;
            case "table":
                EndParagraph(place);
                ReadTable(element, place);
                break;
            default:
                ReadChildren(element, place);
                break;
        }
    }

    /// <summary>
    /// Reads the items of a list.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="place">Where the items stand.</param>
    private void ReadList(IElement list, Place place)
    {
        var number = list.HasAttribute("start") ? NumberOf(list, "start", 0, 1_000_000) : 1;
        foreach (var child in list.Children)
        {
            if (child.LocalName != "li")
            {
                ReadElement(child, place);
                continue;
            }

            _marker = list.LocalName == "ol"
                ? string.Create(CultureInfo.InvariantCulture, $"{number++}.")
                : Bullets[(place.Indent - 1) % Bullets.Length];
            ReadChildren(child, place);
            EndParagraph(place, evenEmpty: _marker is not null);
            _marker = null;
        }
    }

    /// <summary>
    /// Reads a table; one inside a cell gives its paragraphs to the cell.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="place">Where it stands.</param>
    private void ReadTable(IElement table, Place place)
    {
        var rows = new List<IReadOnlyList<TextTableCell>>();
        foreach (var row in table.QuerySelectorAll("tr").Where(r => r.Closest("table") == table))
        {
            var cells = new List<TextTableCell>();
            foreach (var cell in row.Children.Where(static c => c.LocalName is "td" or "th"))
            {
                var inside = new TextDocumentReader();
                var within = new Place(cell.LocalName == "th" ? TextStyle.Bold : TextStyle.None, AlignmentOf(cell, TextAlignment.Left), 0, 0);
                inside.ReadChildren(cell, within);
                inside.EndParagraph(within);
                cells.Add(new TextTableCell(NumberOf(cell, "colspan", 1, MaxColumns + 1), [.. inside._blocks.SelectMany(Flatten)]));
            }

            if (cells.Count > 0)
            {
                rows.Add(cells);
            }
        }

        if (rows.Count == 0)
        {
            return;
        }

        var columns = rows.Max(static r => r.Sum(static c => c.Columns));
        if (columns > MaxColumns)
        {
            throw new DomainException(Texts.T("Таблиця може мати не більше {0} стовпців.", MaxColumns));
        }

        // An item of a list that begins with a table keeps its mark on a line of its own.
        EndParagraph(place, evenEmpty: _marker is not null);
        _blocks.Add(new TextTable(columns, rows));
    }

    /// <summary>
    /// Adds text the way a browser shows it: white space of any length is one space, none at the beginning of a line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Its style.</param>
    private void AddText(string text, TextStyle style)
    {
        foreach (var character in text)
        {
            if (character is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                if (_spans.Count > 0 && _spans[^1].Text[^1] is not (' ' or '\n'))
                {
                    Append(' ', style);
                }
            }
            else
            {
                Append(character, style);
            }
        }
    }

    /// <summary>
    /// Adds a character.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="style">Its style.</param>
    private void Append(char character, TextStyle style)
    {
        if (_spans.Count == 0 || _spans[^1].Style != style)
        {
            _spans.Add((new StringBuilder(), style));
        }

        _ = _spans[^1].Text.Append(character);
    }

    /// <summary>
    /// Ends the paragraph being read.
    /// </summary>
    /// <param name="place">Where it stands.</param>
    /// <param name="evenEmpty">Whether one without text is kept: an author leaves empty lines on purpose.</param>
    private void EndParagraph(Place place, bool evenEmpty = false)
    {
        // The last line break of a paragraph shows nothing.
        if (_spans.Count > 0 && _spans[^1].Text[^1] is ' ' or '\n')
        {
            var last = _spans[^1].Text;
            last.Length--;
            if (last.Length == 0)
            {
                _spans.RemoveAt(_spans.Count - 1);
            }
        }

        if (_spans.Count == 0 && !evenEmpty)
        {
            return;
        }

        _blocks.Add(new TextParagraph(_spans.ConvertAll(static s => new TextSpan(s.Text.ToString(), s.Style)), place.Alignment, place.Heading, place.Indent, _marker));
        _spans.Clear();
        _marker = null;
    }

    /// <summary>
    /// What the elements around a text say of it.
    /// </summary>
    /// <param name="Style">The style.</param>
    /// <param name="Alignment">The alignment.</param>
    /// <param name="Heading">The level of the heading it is in.</param>
    /// <param name="Indent">In how many lists it is.</param>
    private readonly record struct Place(TextStyle Style, TextAlignment Alignment, int Heading, int Indent);
}
