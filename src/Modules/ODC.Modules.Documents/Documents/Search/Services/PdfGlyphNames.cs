using System.Globalization;
using System.Text;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The encodings of simple fonts and the names of their characters (ISO 32000-1, annex D; the Adobe Glyph List for the
/// letters a document in Ukrainian or a Latin language uses). A name that is not known here stands for nothing.
/// </summary>
internal static class PdfGlyphNames
{
    /// <summary>
    /// The characters 0x80–0x9F of the encoding of Windows (a replacement character where there is none).
    /// </summary>
    private const string WindowsHigh = "€•‚ƒ„…†‡ˆ‰Š‹Œ•Ž••‘’“”•–—˜™š›œ•žŸ";

    /// <summary>
    /// The characters 0x80–0xFF of the encoding of Mac OS.
    /// </summary>
    private const string MacHigh =
        "ÄÅÇÉÑÖÜáàâäãåçéèêëíìîïñóòôöõúùûü†°¢£§•¶ß®©™´¨≠ÆØ∞±≤≥¥µ∂∑∏π∫ªºΩæø"
        + "¿¡¬√ƒ≈∆«»…\u00A0ÀÃÕŒœ–—“”‘’÷◊ÿŸ⁄€‹›ﬁﬂ‡·‚„‰ÂÊÁËÈÍÎÏÌÓÔ\uF8FFÒÚÛÙıˆ˜¯˘˙˚¸˝˛ˇ";

    /// <summary>
    /// The characters of Adobe's standard encoding that are not those of ASCII.
    /// </summary>
    private static readonly Dictionary<int, char> StandardOwn = new()
    {
        [0x27] = '’', [0x60] = '‘', [0xA1] = '¡', [0xA2] = '¢', [0xA3] = '£', [0xA4] = '⁄', [0xA5] = '¥', [0xA6] = 'ƒ',
        [0xA7] = '§', [0xA8] = '¤', [0xA9] = '\'', [0xAA] = '“', [0xAB] = '«', [0xAC] = '‹', [0xAD] = '›', [0xAE] = 'ﬁ',
        [0xAF] = 'ﬂ', [0xB1] = '–', [0xB2] = '†', [0xB3] = '‡', [0xB4] = '·', [0xB6] = '¶', [0xB7] = '•', [0xB8] = '‚',
        [0xB9] = '„', [0xBA] = '”', [0xBB] = '»', [0xBC] = '…', [0xBD] = '‰', [0xBF] = '¿', [0xD0] = '—', [0xE1] = 'Æ',
        [0xE3] = 'ª', [0xE8] = 'Ł', [0xE9] = 'Ø', [0xEA] = 'Œ', [0xEB] = 'º', [0xF1] = 'æ', [0xF5] = 'ı', [0xF8] = 'ł',
        [0xF9] = 'ø', [0xFA] = 'œ', [0xFB] = 'ß',
    };

    /// <summary>
    /// The names that are not a letter itself, a letter with an accent, or a number.
    /// </summary>
    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["space"] = " ", ["nbspace"] = " ", ["exclam"] = "!", ["quotedbl"] = "\"", ["numbersign"] = "#", ["dollar"] = "$",
        ["percent"] = "%", ["ampersand"] = "&", ["quotesingle"] = "'", ["parenleft"] = "(", ["parenright"] = ")",
        ["asterisk"] = "*", ["plus"] = "+", ["comma"] = ",", ["hyphen"] = "-", ["minus"] = "−", ["period"] = ".",
        ["slash"] = "/", ["zero"] = "0", ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5",
        ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["colon"] = ":", ["semicolon"] = ";",
        ["less"] = "<", ["equal"] = "=", ["greater"] = ">", ["question"] = "?", ["at"] = "@", ["bracketleft"] = "[",
        ["backslash"] = "\\", ["bracketright"] = "]", ["underscore"] = "_", ["braceleft"] = "{", ["bar"] = "|",
        ["braceright"] = "}", ["quoteleft"] = "‘", ["quoteright"] = "’", ["quotedblleft"] = "“", ["quotedblright"] = "”",
        ["quotesinglbase"] = "‚", ["quotedblbase"] = "„", ["guillemotleft"] = "«", ["guillemotright"] = "»",
        ["guilsinglleft"] = "‹", ["guilsinglright"] = "›", ["endash"] = "–", ["emdash"] = "—", ["bullet"] = "•",
        ["ellipsis"] = "…", ["section"] = "§", ["paragraph"] = "¶", ["copyright"] = "©", ["registered"] = "®",
        ["trademark"] = "™", ["degree"] = "°", ["periodcentered"] = "·", ["Euro"] = "€", ["sterling"] = "£",
        ["fi"] = "fi", ["fl"] = "fl", ["ff"] = "ff", ["ffi"] = "ffi", ["ffl"] = "ffl", ["AE"] = "Æ", ["ae"] = "æ",
        ["OE"] = "Œ", ["oe"] = "œ", ["Oslash"] = "Ø", ["oslash"] = "ø", ["Lslash"] = "Ł", ["lslash"] = "ł",
        ["Dcroat"] = "Đ", ["dcroat"] = "đ", ["Eth"] = "Ð", ["eth"] = "ð", ["Thorn"] = "Þ", ["thorn"] = "þ",
        ["germandbls"] = "ß", ["dotlessi"] = "ı",
        ["afii10023"] = "Ё", ["afii10050"] = "Ґ", ["afii10051"] = "Ђ", ["afii10052"] = "Ѓ", ["afii10053"] = "Є",
        ["afii10054"] = "Ѕ", ["afii10055"] = "І", ["afii10056"] = "Ї", ["afii10057"] = "Ј", ["afii10062"] = "Ў",
        ["afii10071"] = "ё", ["afii10098"] = "ґ", ["afii10099"] = "ђ", ["afii10100"] = "ѓ", ["afii10101"] = "є",
        ["afii10102"] = "ѕ", ["afii10103"] = "і", ["afii10104"] = "ї", ["afii10105"] = "ј", ["afii10110"] = "ў",
        ["afii61352"] = "№",
    };

    /// <summary>
    /// The accents a name ends with, as characters that join the letter before them.
    /// </summary>
    private static readonly Dictionary<string, char> Accents = new(StringComparer.Ordinal)
    {
        ["grave"] = '\u0300', ["acute"] = '\u0301', ["circumflex"] = '\u0302', ["tilde"] = '\u0303', ["macron"] = '\u0304',
        ["breve"] = '\u0306', ["dotaccent"] = '\u0307', ["dieresis"] = '\u0308', ["ring"] = '\u030A', ["caron"] = '\u030C',
        ["commaaccent"] = '\u0326', ["cedilla"] = '\u0327', ["ogonek"] = '\u0328',
    };

    /// <summary>
    /// What a code of an encoding stands for.
    /// </summary>
    /// <param name="encoding">The name of the encoding, or <see langword="null"/> for the standard one.</param>
    /// <param name="code">The code (a byte).</param>
    /// <returns>The character, or an empty text.</returns>
    public static string CharacterOf(string? encoding, int code)
    {
        if (code < 0x20)
        {
            return string.Empty;
        }

        return encoding switch
        {
            "WinAnsiEncoding" => (code is >= 0x80 and < 0xA0 ? WindowsHigh[code - 0x80] : (char)code).ToString(),
            "MacRomanEncoding" => (code >= 0x80 ? MacHigh[code - 0x80] : (char)code).ToString(),
            _ when StandardOwn.TryGetValue(code, out var own) => own.ToString(),
            _ => code < 0x7F ? ((char)code).ToString() : string.Empty,
        };
    }

    /// <summary>
    /// What a name of a character stands for.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The text, or an empty one for a name that tells nothing.</returns>
    public static string TextOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        // "a.sc" is a small capital of "a".
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var plain = dot > 0 ? name[..dot] : name;
        if (Named.TryGetValue(plain, out var text))
        {
            return text;
        }

        if (plain.Length == 1)
        {
            return char.IsAsciiLetter(plain[0]) ? plain : string.Empty;
        }

        if (plain.Length >= 7 && plain.StartsWith("uni", StringComparison.Ordinal))
        {
            return FromHexadecimal(plain.AsSpan(3, 4));
        }

        if (plain.Length is >= 5 and <= 7 && plain[0] == 'u')
        {
            return FromHexadecimal(plain.AsSpan(1));
        }

        if (plain.StartsWith("afii", StringComparison.Ordinal) && int.TryParse(plain.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return CyrillicOf(number);
        }

        return char.IsAsciiLetter(plain.Length > 0 ? plain[0] : ' ') && Accents.TryGetValue(plain[1..], out var accent)
            ? $"{plain[0]}{accent}".Normalize(NormalizationForm.FormC)
            : string.Empty;
    }

    /// <summary>
    /// The Cyrillic letter of a number of the glyph registry (А–Я without Ё, then а–я).
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The letter, or an empty text.</returns>
    private static string CyrillicOf(int number) => number switch
    {
        >= 10017 and <= 10022 => ((char)('А' + number - 10017)).ToString(),
        >= 10024 and <= 10049 => ((char)('Ж' + number - 10024)).ToString(),
        >= 10065 and <= 10070 => ((char)('а' + number - 10065)).ToString(),
        >= 10072 and <= 10097 => ((char)('ж' + number - 10072)).ToString(),
        _ => string.Empty,
    };

    /// <summary>
    /// The character of a code point in hexadecimal digits.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The character, or an empty text.</returns>
    private static string FromHexadecimal(ReadOnlySpan<char> digits)
        => int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) && Rune.IsValid(code) ? new Rune(code).ToString() : string.Empty;
}
