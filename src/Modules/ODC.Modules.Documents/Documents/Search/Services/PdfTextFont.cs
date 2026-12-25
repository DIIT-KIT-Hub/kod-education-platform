using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A font of a page, as far as the text needs it: what its codes stand for and how wide they are.
/// </summary>
internal sealed class PdfTextFont
{
    /// <summary>
    /// The width of a character the font says nothing about, in thousandths of its size.
    /// </summary>
    private const double DefaultWidth = 500;

    /// <summary>
    /// The codes of a composite font.
    /// </summary>
    private const int MaxCode = 65_535;

    /// <summary>
    /// What the codes stand for.
    /// </summary>
    private readonly Dictionary<int, string> _characters;

    /// <summary>
    /// The widths of the codes, in thousandths of the size.
    /// </summary>
    private readonly Dictionary<int, double> _widths = [];

    /// <summary>
    /// Whether a code takes two bytes.
    /// </summary>
    private readonly bool _twoBytes;

    /// <summary>
    /// Whether a code is the character itself in UTF-16.
    /// </summary>
    private readonly bool _isUnicode;

    /// <summary>
    /// The part of the font's size one unit of a width is.
    /// </summary>
    private readonly double _unit = 0.001;

    /// <summary>
    /// The width of the codes without one.
    /// </summary>
    private readonly double _defaultWidth = DefaultWidth;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfTextFont"/> class.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="font">The font's dictionary.</param>
    /// <param name="budget">The budget of the file.</param>
    public PdfTextFont(PdfFile file, PdfValue font, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(budget);
        _characters = ReadMap(file, font, budget);
        if (font.NameAt("Subtype") == "Type0")
        {
            _twoBytes = true;
            _isUnicode = _characters.Count == 0
                && file.Resolve(font["Encoding"]) is { Kind: PdfValueKind.Name } encoding
                && (encoding.Name.Contains("UTF16", StringComparison.Ordinal) || encoding.Name.Contains("UCS2", StringComparison.Ordinal));
            if (file.Resolve(font["DescendantFonts"]) is { IsArray: true, Items.Count: > 0 } fonts
                && file.Resolve(fonts.Items[0]) is { IsDictionary: true } descendant)
            {
                _defaultWidth = NumberOf(file, descendant["DW"]) ?? 1000;
                ReadCompositeWidths(file, descendant, budget);
            }

            return;
        }

        ReadEncoding(file, font);
        if (font.NameAt("Subtype") == "Type3" && file.Resolve(font["FontMatrix"]) is { IsArray: true, Items.Count: 6 } matrix)
        {
            _unit = Math.Abs(NumberOf(file, matrix.Items[0]) ?? _unit);
        }

        _defaultWidth = NumberOf(file, file.Resolve(font["FontDescriptor"])?["MissingWidth"]) is { } missing and > 0 ? missing : DefaultWidth;
        if (file.Resolve(font["Widths"]) is { IsArray: true } widths)
        {
            var first = (int)Math.Clamp(NumberOf(file, font["FirstChar"]) ?? 0, 0, byte.MaxValue);
            for (var i = 0; i < widths.Items.Count && first + i <= byte.MaxValue; i++)
            {
                _widths[first + i] = NumberOf(file, widths.Items[i]) ?? _defaultWidth;
            }
        }
    }

    /// <summary>
    /// Reads the characters of a string a page shows.
    /// </summary>
    /// <param name="bytes">The string.</param>
    /// <returns>The characters.</returns>
    public IEnumerable<PdfGlyph> Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var step = _twoBytes ? 2 : 1;
        for (var i = 0; i + step <= bytes.Length; i += step)
        {
            var code = _twoBytes ? (bytes[i] << 8) | bytes[i + 1] : bytes[i];
            var text = _isUnicode ? ((char)code).ToString() : _characters.GetValueOrDefault(code, string.Empty);
            yield return new PdfGlyph(text, _widths.GetValueOrDefault(code, _defaultWidth) * _unit, !_twoBytes && code == ' ');
        }
    }

    /// <summary>
    /// A number of the file, a reference followed.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="value">The value.</param>
    /// <returns>The number, or <see langword="null"/> for anything else.</returns>
    private static double? NumberOf(PdfFile file, PdfValue? value)
        => file.Resolve(value) is { Kind: PdfValueKind.Number } number ? (double)number.Number : null;

    /// <summary>
    /// Reads the map from the codes to characters the file brings.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="font">The font's dictionary.</param>
    /// <param name="budget">The budget of the file.</param>
    /// <returns>The map; an empty one without it, or when it cannot be read.</returns>
    private static Dictionary<int, string> ReadMap(PdfFile file, PdfValue font, PdfBudget budget)
    {
        if (font["ToUnicode"] is not { IsReference: true } reference || file.Get(reference.ObjectNumber) is not { IsStream: true } stream)
        {
            return [];
        }

        try
        {
            return PdfCharacterMap.Read(file.Decode(stream), budget);
        }
        catch (PdfStructureException exception) when (!exception.TooComplex)
        {
            return [];
        }
    }

    /// <summary>
    /// Reads the encoding of a simple font; what the font's own map says stays.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="font">The font's dictionary.</param>
    private void ReadEncoding(PdfFile file, PdfValue font)
    {
        var encoding = file.Resolve(font["Encoding"]);
        var name = encoding is { Kind: PdfValueKind.Name } ? encoding.Name : encoding?.NameAt("BaseEncoding");
        var own = new Dictionary<int, string>();
        if (file.Resolve(encoding?["Differences"]) is { IsArray: true } differences)
        {
            var code = 0;
            foreach (var item in differences.Items.Select(file.Resolve))
            {
                if (item is { Kind: PdfValueKind.Number })
                {
                    code = (int)Math.Clamp(item.Number, 0, byte.MaxValue);
                }
                else if (item is { Kind: PdfValueKind.Name })
                {
                    own[code++] = PdfGlyphNames.TextOf(item.Name);
                }
            }
        }

        for (var code = 0; code <= byte.MaxValue; code++)
        {
            _ = _characters.TryAdd(code, own.TryGetValue(code, out var text) ? text : PdfGlyphNames.CharacterOf(name, code));
        }
    }

    /// <summary>
    /// Reads the widths of a composite font: <c>first [w w …]</c> or <c>first last w</c>. Its codes are taken for the
    /// identifiers of the characters, as they are with the encoding every writer uses.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="descendant">The font that holds them.</param>
    /// <param name="budget">The budget of the file.</param>
    private void ReadCompositeWidths(PdfFile file, PdfValue descendant, PdfBudget budget)
    {
        if (file.Resolve(descendant["W"]) is not { IsArray: true } widths)
        {
            return;
        }

        var at = 0;
        while (at + 1 < widths.Items.Count)
        {
            budget.Step();
            var first = (int)Math.Clamp(NumberOf(file, widths.Items[at]) ?? 0, 0, MaxCode);
            if (file.Resolve(widths.Items[at + 1]) is { IsArray: true } list)
            {
                for (var i = 0; i < list.Items.Count && first + i <= MaxCode; i++)
                {
                    budget.Step();
                    _widths[first + i] = NumberOf(file, list.Items[i]) ?? _defaultWidth;
                }

                at += 2;
                continue;
            }

            var last = (int)Math.Clamp(NumberOf(file, widths.Items[at + 1]) ?? 0, 0, MaxCode);
            var width = at + 2 < widths.Items.Count ? NumberOf(file, widths.Items[at + 2]) ?? _defaultWidth : _defaultWidth;
            for (var code = first; code <= last; code++)
            {
                budget.Step();
                _widths[code] = width;
            }

            at += 3;
        }
    }
}
