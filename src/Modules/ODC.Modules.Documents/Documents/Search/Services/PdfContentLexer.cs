using System.Globalization;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads the tokens of a decoded content stream or character map. It builds nothing but the token at hand, so a page of a
/// million operators costs time (counted by the budget) and no memory; what it does not understand it passes over.
/// </summary>
/// <param name="data">The decoded data.</param>
/// <param name="budget">The budget of the file.</param>
internal sealed class PdfContentLexer(byte[] data, PdfBudget budget)
{
    /// <summary>
    /// Where the next token is looked for.
    /// </summary>
    private int _at;

    /// <summary>
    /// Reads the next token.
    /// </summary>
    /// <returns>The token; <see cref="PdfTokenKind.End"/> after the last one.</returns>
    public PdfToken Next()
    {
        SkipBlank();
        if (_at >= data.Length)
        {
            return new PdfToken(PdfTokenKind.End);
        }

        budget.Step();
        switch (data[_at])
        {
            case (byte)'(':
                return ReadLiteral();
            case (byte)'<' when Peek(1) == '<':
            case (byte)'>' when Peek(1) == '>':
                _at += 2;
                return new PdfToken(PdfTokenKind.Dictionary);
            case (byte)'<':
                return ReadHexadecimal();
            case (byte)'/':
                return ReadName();
            case (byte)'[':
                _at++;
                return new PdfToken(PdfTokenKind.ArrayStart);
            case (byte)']':
                _at++;
                return new PdfToken(PdfTokenKind.ArrayEnd);
            case (byte)')' or (byte)'>' or (byte)'{' or (byte)'}':
                _at++;
                return new PdfToken(PdfTokenKind.Operator);
            default:
                return ReadWord();
        }
    }

    /// <summary>
    /// Passes over the data of an inline image, up to the word <c>EI</c> that ends it.
    /// </summary>
    public void SkipImage()
    {
        var start = _at;
        for (_at++; _at + 1 < data.Length; _at++)
        {
            if (data[_at] == 'E'
                && data[_at + 1] == 'I'
                && PdfParser.IsWhite(data[_at - 1])
                && (_at + 2 >= data.Length || PdfParser.IsWhite(data[_at + 2])))
            {
                _at += 2;
                budget.Bytes(_at - start);
                return;
            }
        }

        _at = data.Length;
        budget.Bytes(_at - start);
    }

    /// <summary>
    /// The value of a hexadecimal digit.
    /// </summary>
    /// <param name="digit">The character.</param>
    /// <returns>The value, or -1 for another character.</returns>
    private static int HexOf(int digit) => digit switch
    {
        >= '0' and <= '9' => digit - '0',
        >= 'A' and <= 'F' => digit - 'A' + 10,
        >= 'a' and <= 'f' => digit - 'a' + 10,
        _ => -1,
    };

    /// <summary>
    /// The byte some places ahead.
    /// </summary>
    /// <param name="ahead">How far.</param>
    /// <returns>The byte, or -1 after the end.</returns>
    private int Peek(int ahead) => _at + ahead < data.Length ? data[_at + ahead] : -1;

    /// <summary>
    /// Passes over white space and comments.
    /// </summary>
    private void SkipBlank()
    {
        var start = _at;
        while (_at < data.Length)
        {
            if (data[_at] == '%')
            {
                while (_at < data.Length && data[_at] is not (10 or 13))
                {
                    _at++;
                }
            }
            else if (PdfParser.IsWhite(data[_at]))
            {
                _at++;
            }
            else
            {
                break;
            }
        }

        budget.Bytes(_at - start);
    }

    /// <summary>
    /// Reads a string in parentheses with its escapes.
    /// </summary>
    /// <returns>The token.</returns>
    private PdfToken ReadLiteral()
    {
        var start = _at++;
        var bytes = new List<byte>();
        var depth = 1;
        while (_at < data.Length)
        {
            var b = data[_at++];
            if (b == '\\')
            {
                ReadEscape(bytes);
                continue;
            }

            depth += b switch
            {
                (byte)'(' => 1,
                (byte)')' => -1,
                _ => 0,
            };
            if (depth == 0)
            {
                break;
            }

            bytes.Add(b);
        }

        budget.Bytes(_at - start);
        return new PdfToken(PdfTokenKind.String, Bytes: [.. bytes]);
    }

    /// <summary>
    /// Reads what follows a backslash in a string.
    /// </summary>
    /// <param name="bytes">The bytes of the string so far.</param>
    private void ReadEscape(List<byte> bytes)
    {
        if (_at >= data.Length)
        {
            return;
        }

        var b = data[_at++];
        switch (b)
        {
            case (byte)'n':
                bytes.Add(10);
                break;
            case (byte)'r':
                bytes.Add(13);
                break;
            case (byte)'t':
                bytes.Add(9);
                break;
            case (byte)'b':
                bytes.Add(8);
                break;
            case (byte)'f':
                bytes.Add(12);
                break;
            case 13:
                // A line break after a backslash is no part of the string.
                _at += Peek(0) == 10 ? 1 : 0;
                break;
            case 10:
                break;
            case >= (byte)'0' and <= (byte)'7':
                var code = b - '0';
                for (var i = 0; i < 2 && Peek(0) is >= '0' and <= '7'; i++)
                {
                    code = (code * 8) + (data[_at++] - '0');
                }

                bytes.Add((byte)(code & 0xFF));
                break;
            default:
                bytes.Add(b);
                break;
        }
    }

    /// <summary>
    /// Reads a hexadecimal string.
    /// </summary>
    /// <returns>The token.</returns>
    private PdfToken ReadHexadecimal()
    {
        var start = _at++;
        var bytes = new List<byte>();
        var high = -1;
        while (_at < data.Length && data[_at] != '>')
        {
            var digit = HexOf(data[_at++]);
            if (digit < 0)
            {
                continue;
            }

            if (high < 0)
            {
                high = digit;
            }
            else
            {
                bytes.Add((byte)((high << 4) | digit));
                high = -1;
            }
        }

        if (high >= 0)
        {
            bytes.Add((byte)(high << 4));
        }

        _at = Math.Min(_at + 1, data.Length);
        budget.Bytes(_at - start);
        return new PdfToken(PdfTokenKind.String, Bytes: [.. bytes]);
    }

    /// <summary>
    /// Reads a name with its <c>#xx</c> escapes.
    /// </summary>
    /// <returns>The token.</returns>
    private PdfToken ReadName()
    {
        var name = new StringBuilder();
        for (_at++; _at < data.Length && !PdfParser.IsWhite(data[_at]) && !PdfParser.IsDelimiter(data[_at]); _at++)
        {
            if (data[_at] == '#' && HexOf(Peek(1)) is >= 0 and var high && HexOf(Peek(2)) is >= 0 and var low)
            {
                _ = name.Append((char)((high << 4) | low));
                _at += 2;
            }
            else
            {
                _ = name.Append((char)data[_at]);
            }
        }

        budget.Bytes(name.Length);
        return new PdfToken(PdfTokenKind.Name, name.ToString());
    }

    /// <summary>
    /// Reads a number or an operator.
    /// </summary>
    /// <returns>The token.</returns>
    private PdfToken ReadWord()
    {
        var start = _at;
        while (_at < data.Length && !PdfParser.IsWhite(data[_at]) && !PdfParser.IsDelimiter(data[_at]))
        {
            _at++;
        }

        budget.Bytes(_at - start);
        var word = Encoding.Latin1.GetString(data, start, _at - start);
        return word[0] is (>= '0' and <= '9') or '+' or '-' or '.' && double.TryParse(word, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? new PdfToken(PdfTokenKind.Number, Number: number)
            : new PdfToken(PdfTokenKind.Operator, word);
    }
}
