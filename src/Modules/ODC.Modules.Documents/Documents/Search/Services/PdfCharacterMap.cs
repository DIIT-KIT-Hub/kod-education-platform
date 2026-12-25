using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// What the codes of a font stand for, as the file says itself (<c>/ToUnicode</c>, ISO 32000-1 §9.10.3).
/// </summary>
internal static class PdfCharacterMap
{
    /// <summary>
    /// The most codes read; a font has no more (two bytes a code).
    /// </summary>
    private const int MaxCodes = 65_536;

    /// <summary>
    /// The most characters one code stands for.
    /// </summary>
    private const int MaxCharacters = 16;

    /// <summary>
    /// Reads a map.
    /// </summary>
    /// <param name="data">The decoded map.</param>
    /// <param name="budget">The budget of the file.</param>
    /// <returns>The text of each code.</returns>
    public static Dictionary<int, string> Read(byte[] data, PdfBudget budget)
    {
        var map = new Dictionary<int, string>();
        var lexer = new PdfContentLexer(data, budget);
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.End)
            {
                return map;
            }

            switch (token.Text)
            {
                case "beginbfchar":
                    ReadCharacters(lexer, map);
                    break;
                case "beginbfrange":
                    ReadRanges(lexer, map, budget);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// The number a code's bytes write.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The code.</returns>
    private static int CodeOf(byte[] bytes)
    {
        var code = 0;
        foreach (var b in bytes.AsSpan(0, Math.Min(bytes.Length, 3)))
        {
            code = (code << 8) | b;
        }

        return code;
    }

    /// <summary>
    /// The text a map writes in UTF-16BE.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text.</returns>
    private static string TextOf(byte[] bytes)
        => bytes.Length == 1 ? ((char)bytes[0]).ToString() : Encoding.BigEndianUnicode.GetString(bytes, 0, Math.Min(bytes.Length, MaxCharacters * 2) & ~1);

    /// <summary>
    /// Adds a code, the first one of a number only.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <param name="code">The code.</param>
    /// <param name="text">Its text.</param>
    private static void Add(Dictionary<int, string> map, int code, string text)
    {
        if (map.Count < MaxCodes)
        {
            _ = map.TryAdd(code, text);
        }
    }

    /// <summary>
    /// Reads single codes: pairs of the code and its text.
    /// </summary>
    /// <param name="lexer">The lexer.</param>
    /// <param name="map">The map.</param>
    private static void ReadCharacters(PdfContentLexer lexer, Dictionary<int, string> map)
    {
        while (lexer.Next() is { Kind: PdfTokenKind.String, Bytes: { } code })
        {
            if (lexer.Next() is { Kind: PdfTokenKind.String, Bytes: { } text })
            {
                Add(map, CodeOf(code), TextOf(text));
            }
        }
    }

    /// <summary>
    /// Reads ranges: the first and the last code, then the text of the first one (the last character grows with the code) or
    /// an array with the text of each.
    /// </summary>
    /// <param name="lexer">The lexer.</param>
    /// <param name="map">The map.</param>
    /// <param name="budget">The budget of the file.</param>
    private static void ReadRanges(PdfContentLexer lexer, Dictionary<int, string> map, PdfBudget budget)
    {
        while (lexer.Next() is { Kind: PdfTokenKind.String, Bytes: { } first })
        {
            if (lexer.Next() is not { Kind: PdfTokenKind.String, Bytes: { } last })
            {
                return;
            }

            var code = CodeOf(first);
            var end = Math.Min(CodeOf(last), code + MaxCodes - 1);
            var target = lexer.Next();
            if (target.Kind == PdfTokenKind.ArrayStart)
            {
                while (lexer.Next() is { Kind: PdfTokenKind.String, Bytes: { } text })
                {
                    if (code <= end)
                    {
                        Add(map, code++, TextOf(text));
                    }
                }
            }
            else if (target.Bytes is { Length: > 0 } text)
            {
                var start = TextOf(text);
                for (var i = 0; code + i <= end && map.Count < MaxCodes; i++)
                {
                    budget.Step();
                    Add(map, code + i, start[..^1] + (char)(start[^1] + i));
                }
            }
        }
    }
}
