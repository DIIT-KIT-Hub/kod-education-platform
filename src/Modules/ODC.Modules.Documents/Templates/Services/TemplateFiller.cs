using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ODC.Modules.Documents.Templates.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Templates.Services;

/// <summary>
/// Finds and fills in the places of a template: <c>{{key}}</c> in the body, its tables and text boxes, the headers, the
/// footers and the notes. Word splits a text into runs as it likes, so a place is looked for in the text of the whole
/// paragraph: the value takes the formatting of the run its first brace is in. A value is text and nothing else: it is
/// never read for places again, nor as markup.
/// </summary>
internal static partial class TemplateFiller
{
    /// <summary>
    /// How many places a template may have, repeated ones included: with the longest value it still makes a file of a
    /// bounded size.
    /// </summary>
    public const int MaxOccurrences = 2000;

    /// <summary>
    /// How much of something that is no key is shown to whoever prepares the template.
    /// </summary>
    private const int ExcerptLength = 40;

    /// <summary>
    /// What stands in an instruction for the field inside it.
    /// </summary>
    private const char Nested = '\uFFFC';

    /// <summary>
    /// The namespace of the elements of a text document.
    /// </summary>
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// Lists the places of a file, each once in their order. What is no key (a brace left open, other characters) is listed
    /// as it stands: nothing fills it in, so it is reported as unknown.
    /// </summary>
    /// <param name="package">The file.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="DomainException">The file has fields that bring something in, or too many places.</exception>
    public static List<string> FindPlaceholders(DocxPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var found = new List<string>();
        foreach (var part in package.TextParts)
        {
            var xml = ReadPart(package, part);
            found.AddRange(Paragraphs(xml).SelectMany(static texts => Places(string.Concat(texts.Select(static t => t.Value)))).Select(static p => p.Key));
        }

        EnsureBounded(found.Count);
        return [.. found.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Puts the values into the places of a file.
    /// </summary>
    /// <param name="package">The file, changed in place.</param>
    /// <param name="values">The values by their keys.</param>
    /// <exception cref="DomainException">A place has no value.</exception>
    public static void Fill(DocxPackage package, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(values);
        var occurrences = 0;
        var unknown = new List<string>();
        foreach (var part in package.TextParts)
        {
            var xml = ReadPart(package, part);
            var changed = false;
            foreach (var texts in Paragraphs(xml))
            {
                var places = Places(string.Concat(texts.Select(static t => t.Value)));
                if (places.Count == 0)
                {
                    continue;
                }

                occurrences += places.Count;
                EnsureBounded(occurrences);
                unknown.AddRange(places.Select(static p => p.Key).Where(key => !values.ContainsKey(key)));
                if (unknown.Count == 0)
                {
                    Fill(texts, places, values);
                    changed = true;
                }
            }

            if (changed)
            {
                // A control bound to a property of the file shows that property, not what was written into it: the converter
                // to PDF put the key back over the value (review R10-E05).
                xml.Descendants().Where(static e => e.Name.LocalName == "dataBinding").ToList().ForEach(static e => e.Remove());
                package.Replace(part, xml);
            }
        }

        if (unknown.Count > 0)
        {
            throw new DomainException(TemplateFields.UnknownMessage([.. unknown.Distinct(StringComparer.Ordinal)]));
        }
    }

    /// <summary>
    /// The texts of every paragraph in their order; a paragraph inside a text box is one of its own.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <returns>The text elements by paragraphs.</returns>
    private static List<List<XElement>> Paragraphs(XDocument xml)
    {
        var paragraphs = new List<List<XElement>>();
        var known = new Dictionary<XElement, List<XElement>>();
        foreach (var text in xml.Descendants(W + "t"))
        {
            if (text.Ancestors(W + "p").FirstOrDefault() is not { } paragraph)
            {
                continue;
            }

            if (!known.TryGetValue(paragraph, out var texts))
            {
                texts = [];
                known.Add(paragraph, texts);
                paragraphs.Add(texts);
            }

            texts.Add(text);
        }

        return paragraphs;
    }

    /// <summary>
    /// The places in the text of a paragraph.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Where each begins and ends, and its key.</returns>
    private static List<(int Start, int End, string Key)> Places(string text)
        => [.. PlacePattern().Matches(text).Select(static match => (match.Index, match.Index + match.Length, KeyOf(match)))];

    /// <summary>
    /// The key of a place: Word begins a sentence with a capital letter by itself, so the case does not matter.
    /// </summary>
    /// <param name="match">The place.</param>
    /// <returns>The key, or an excerpt of what stands there instead of one.</returns>
    private static string KeyOf(Match match)
    {
        var inside = match.Groups["key"].Value.Trim();
        if (match.Groups["end"].Success && KeyPattern().IsMatch(inside))
        {
            return inside.ToLowerInvariant();
        }

        var whole = match.Groups["end"].Success ? $"{{{{{inside}}}}}" : $"{{{{{inside}";
        return whole.Length > ExcerptLength ? $"{whole[..ExcerptLength]}…" : whole;
    }

    /// <summary>
    /// Fills in the places of a paragraph, the last one first, so those before it stay where they were found.
    /// </summary>
    /// <param name="texts">The text elements of the paragraph.</param>
    /// <param name="places">The places.</param>
    /// <param name="values">The values.</param>
    private static void Fill(List<XElement> texts, List<(int Start, int End, string Key)> places, IReadOnlyDictionary<string, string> values)
    {
        var starts = new int[texts.Count + 1];
        for (var i = 0; i < texts.Count; i++)
        {
            starts[i + 1] = starts[i] + texts[i].Value.Length;
        }

        var written = texts.ConvertAll(static t => new StringBuilder(t.Value));
        var changed = new bool[texts.Count];
        for (var p = places.Count - 1; p >= 0; p--)
        {
            var (start, end, key) = places[p];
            for (var i = texts.Count - 1; i >= 0; i--)
            {
                var from = Math.Max(start, starts[i]);
                var to = Math.Min(end, starts[i + 1]);
                if (from >= to)
                {
                    continue;
                }

                _ = written[i].Remove(from - starts[i], to - from);
                if (from == start)
                {
                    _ = written[i].Insert(from - starts[i], Clean(values[key]));
                }

                changed[i] = true;
            }
        }

        for (var i = 0; i < texts.Count; i++)
        {
            if (changed[i])
            {
                Write(texts[i], written[i].ToString());
            }
        }
    }

    /// <summary>
    /// Writes a text back into its run, its lines apart.
    /// </summary>
    /// <param name="element">The text element.</param>
    /// <param name="text">The text.</param>
    private static void Write(XElement element, string text)
    {
        var nodes = new List<XElement>();
        foreach (var line in text.Split('\n'))
        {
            if (nodes.Count > 0)
            {
                nodes.Add(new XElement(W + "br"));
            }

            nodes.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), line));
        }

        element.ReplaceWith(nodes);
    }

    /// <summary>
    /// A value as XML may hold it: line breaks of one kind, no control characters or halves of a character.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string Clean(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var rune in value.ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (rune.Value > char.MaxValue || XmlConvert.IsXmlChar((char)rune.Value))
            {
                _ = text.Append(rune);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Reads a part with text: only in the format whose places are found and whose fields are checked. In the "strict" format
    /// of Word every element has another name, so nothing would be filled in and no field refused (review R10-E06).
    /// </summary>
    /// <param name="package">The file.</param>
    /// <param name="part">The part.</param>
    /// <returns>The content.</returns>
    /// <exception cref="DomainException">The part is of another format, or has fields that bring something in.</exception>
    private static XDocument ReadPart(DocxPackage package, string part)
    {
        var xml = package.ReadXml(part);
        if (xml.Root?.Name.Namespace != W)
        {
            throw new DomainException(Texts.T("Файл збережено у форматі, який кабінет не вміє заповнювати (Strict Open XML). Відкрийте його у Word, збережіть як звичайний документ «.docx» і завантажте ще раз."));
        }

        CheckFields(xml);
        return xml;
    }

    /// <summary>
    /// Refuses the fields of Word that read another file, a database or a program.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <exception cref="DomainException">There is one.</exception>
    private static void CheckFields(XDocument xml)
    {
        var simple = xml.Descendants(W + "fldSimple").Select(static e => (string?)e.Attribute(W + "instr") ?? string.Empty);
        if (FindInstructions(xml).Concat(simple).Any(static instruction => OutsideFieldPattern().IsMatch(instruction)))
        {
            throw new DomainException(Texts.T("Шаблон містить поля Word, які читають інші файли або програми (INCLUDETEXT, INCLUDEPICTURE, LINK, DDE, DATABASE). Приберіть їх і завантажте файл ще раз."));
        }
    }

    /// <summary>
    /// The instructions of the fields of a part, each put together from its pieces: the name of a field is the first word of its
    /// own instruction, and an address in it that ends with "link" is no such name (review R9-F07). A field inside another one
    /// leaves the mark <see cref="Nested"/> in the outer instruction.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <returns>The instructions.</returns>
    private static List<string> FindInstructions(XDocument xml)
    {
        var found = new List<string>();
        var open = new Stack<(StringBuilder Text, bool IsResult)>();
        var loose = new StringBuilder();
        foreach (var element in xml.Descendants())
        {
            if (element.Name == W + "instrText")
            {
                if (open.TryPeek(out var field))
                {
                    _ = field.IsResult ? field.Text : field.Text.Append(element.Value);
                    if (field.IsResult)
                    {
                        found.Add(element.Value);
                    }

                    continue;
                }

                // Outside a field no program writes one: each piece is judged alone and with those before it.
                found.Add(element.Value);
                _ = loose.Append(element.Value);
                continue;
            }

            if (element.Name != W + "fldChar")
            {
                continue;
            }

            switch ((string?)element.Attribute(W + "fldCharType"))
            {
                case "begin":
                    if (open.TryPeek(out var outer) && !outer.IsResult)
                    {
                        _ = outer.Text.Append(Nested);
                    }

                    open.Push((new StringBuilder(), IsResult: false));
                    break;
                case "separate" when open.TryPop(out var named):
                    open.Push((named.Text, IsResult: true));
                    break;
                case "end" when open.TryPop(out var ended):
                    found.Add(ended.Text.ToString());
                    break;
            }
        }

        found.AddRange(open.Select(static field => field.Text.ToString()));
        found.Add(loose.ToString());
        return found;
    }

    /// <summary>
    /// Refuses more places than a template may have.
    /// </summary>
    /// <param name="count">How many there are.</param>
    /// <exception cref="DomainException">There are too many.</exception>
    private static void EnsureBounded(int count)
    {
        if (count > MaxOccurrences)
        {
            throw new DomainException(Texts.T("Шаблон може мати не більше {0} місць для заповнення.", MaxOccurrences));
        }
    }

    [GeneratedRegex("\\{\\{(?!\\{)(?<key>[^{}]*)(?<end>\\}\\})?", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex PlacePattern();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyPattern();

    // The first word names the field; one a field inside makes a part of is refused too, whatever it would say.
    [GeneratedRegex("^\\W*((INCLUDETEXT|INCLUDEPICTURE|DDEAUTO|DDE|DATABASE|MACROBUTTON|IMPORT|LINK)\\b|\\w*\\uFFFC)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OutsideFieldPattern();
}
