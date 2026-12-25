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
            var xml = package.ReadXml(part);
            CheckFields(xml);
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
            var xml = package.ReadXml(part);
            CheckFields(xml);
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
                _ = text.Append(rune.ToString());
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Refuses the fields of Word that read another file, a database or a program.
    /// </summary>
    /// <param name="xml">The part.</param>
    /// <exception cref="DomainException">There is one.</exception>
    private static void CheckFields(XDocument xml)
    {
        var instructions = string.Concat(xml.Descendants(W + "instrText").Select(static e => e.Value));
        var simple = string.Join('\n', xml.Descendants(W + "fldSimple").Select(static e => (string?)e.Attribute(W + "instr")));
        if (OutsideFieldPattern().IsMatch(instructions) || OutsideFieldPattern().IsMatch(simple))
        {
            throw new DomainException(Texts.T("Шаблон містить поля Word, які читають інші файли або програми (INCLUDETEXT, INCLUDEPICTURE, LINK, DDE, DATABASE). Приберіть їх і завантажте файл ще раз."));
        }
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

    [GeneratedRegex("(INCLUDETEXT|INCLUDEPICTURE|DDEAUTO|DDE|DATABASE|MACROBUTTON|IMPORT)\\b|\\bLINK\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OutsideFieldPattern();
}
