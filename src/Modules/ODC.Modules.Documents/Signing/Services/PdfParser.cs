using System.Globalization;
using System.Text;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Reads the PDF syntax (ISO 32000-2 §7.2–7.3) from a range of bytes without recursion: nesting is kept on a stack of
/// its own and bounded by <see cref="PdfLimits.MaxDepth"/> (review R3-T02: a recursive reader let 300 000 brackets end
/// the process with a stack overflow). Names and strings are decoded as a viewer decodes them, a dictionary with a key
/// twice is refused (a viewer would take one of them, the check could take the other: review R3-T01), and every token
/// counts against the deadline of the <see cref="PdfBudget"/>. A value is either built (<c>build: true</c>, counted
/// against <see cref="PdfLimits.MaxValues"/>, its strings and names against <see cref="PdfLimits.MaxStringBytes"/>) or
/// only scanned for its references, which builds nothing.
/// </summary>
/// <param name="data">The data.</param>
/// <param name="start">Where reading starts.</param>
/// <param name="end">Where the data to read ends.</param>
/// <param name="budget">The budget of the check.</param>
internal sealed class PdfParser(byte[] data, int start, int end, PdfBudget budget)
{
    /// <summary>
    /// The longest number token (a real PDF writes at most a few dozen digits).
    /// </summary>
    private const int MaxNumberLength = 40;

    /// <summary>
    /// The longest word pdf.js reads: it gives up what it was reading at a longer one (review R6-A01).
    /// </summary>
    private const int MaxWordLength = 128;

    /// <summary>
    /// The kinds of tokens.
    /// </summary>
    private enum TokenKind
    {
        /// <summary>No more data.</summary>
        End,

        /// <summary>A number.</summary>
        Number,

        /// <summary>A name.</summary>
        Name,

        /// <summary>A literal string.</summary>
        String,

        /// <summary>A hexadecimal string.</summary>
        HexString,

        /// <summary><c>[</c>.</summary>
        ArrayOpen,

        /// <summary><c>]</c>.</summary>
        ArrayClose,

        /// <summary><c>&lt;&lt;</c>.</summary>
        DictionaryOpen,

        /// <summary><c>&gt;&gt;</c>.</summary>
        DictionaryClose,

        /// <summary>Any other run of regular characters (<c>obj</c>, <c>R</c>, <c>true</c>, …).</summary>
        Keyword,
    }

    /// <summary>
    /// Gets or sets the position.
    /// </summary>
    public int Position { get; set; } = start;

    /// <summary>
    /// Gets the end of the data to read.
    /// </summary>
    public int End => end;

    /// <summary>
    /// Gets the data.
    /// </summary>
    public byte[] Data => data;

    /// <summary>
    /// Gets a value indicating whether a comment holding <c>startxref</c> is refused (what follows a signed version,
    /// review R6-V01): a reader that searches the file backwards for the keyword, as many viewers do, would take the one
    /// in the comment and follow it to a revision the check never saw.
    /// </summary>
    public bool RefusesStartxrefInComments { get; init; }

    /// <summary>
    /// Tells whether a byte is white space (PDF: NUL, tab, line feed, form feed, carriage return, space).
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWhite(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;

    /// <summary>
    /// Tells whether a byte delimits tokens.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    /// <summary>
    /// Skips white space and comments.
    /// </summary>
    public void SkipBlank()
    {
        var from = Position;
        while (Position < end)
        {
            var b = data[Position];
            if (IsWhite(b))
            {
                Position++;
            }
            else if (b == '%')
            {
                var comment = Position;
                while (Position < end && data[Position] is not ((byte)'\r' or (byte)'\n'))
                {
                    Position++;
                }

                if (RefusesStartxrefInComments && data.AsSpan(comment, Position - comment).IndexOf("startxref"u8) >= 0)
                {
                    throw PdfStructureException.Malformed("A comment holds startxref: a reader searching for it would take another revision.");
                }
            }
            else
            {
                break;
            }
        }

        // The bytes passed over count towards the deadline (review R3-Q02: a long comment is work too).
        if (Position > from)
        {
            budget.Bytes(Position - from);
        }
    }

    /// <summary>
    /// Tells whether only white space and comments are left.
    /// </summary>
    /// <returns>Whether they are.</returns>
    public bool AtEnd()
    {
        SkipBlank();
        return Position >= end;
    }

    /// <summary>
    /// Reads the header of an indirect object (<c>12 0 obj</c>) at the position, else leaves the position as it was.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryReadObjectHeader(out int number, out int generation)
    {
        var at = Position;
        number = 0;
        generation = 0;
        if (TryReadInteger(out var n) && n is >= 0 and <= int.MaxValue
            && TryReadInteger(out var g) && g is >= 0 and <= ushort.MaxValue
            && TryReadKeyword("obj"u8))
        {
            number = (int)n;
            generation = (int)g;
            return true;
        }

        Position = at;
        return false;
    }

    /// <summary>
    /// Reads what a lenient reader takes for the header of an indirect object: two numbers in any form (<c>1.</c>,
    /// <c>1.0</c>, <c>+1</c>) and <c>obj</c>, else leaves the position as it was (review R3-X02: pdf.js reads the first
    /// object of a file so, to find its linearization dictionary).
    /// </summary>
    /// <returns>Whether there is one.</returns>
    public bool TryReadAnyObjectHeader()
    {
        var at = Position;
#pragma warning disable S1764 // Each call reads the next token: two numbers in a row.
        if (Next().Kind == TokenKind.Number && Next().Kind == TokenKind.Number && TryReadKeyword("obj"u8))
#pragma warning restore S1764
        {
            return true;
        }

        Position = at;
        return false;
    }

    /// <summary>
    /// Reads an integer token, else leaves the position as it was.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryReadInteger(out long value)
    {
        var at = Position;
        var token = Next();
        if (token.Kind == TokenKind.Number && ParseNumber(token) is { IsInteger: true } number && number.TryInteger(out value))
        {
            return true;
        }

        Position = at;
        value = 0;
        return false;
    }

    /// <summary>
    /// Reads an integer token.
    /// </summary>
    /// <returns>The integer.</returns>
    public long ReadInteger() => TryReadInteger(out var value) ? value : throw PdfStructureException.Malformed("An integer was expected.");

    /// <summary>
    /// Reads a keyword, else leaves the position as it was.
    /// </summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Whether it was there.</returns>
    public bool TryReadKeyword(ReadOnlySpan<byte> keyword)
    {
        var at = Position;
        var token = Next();
        if (token.Kind == TokenKind.Keyword && data.AsSpan(token.Start, token.End - token.Start).SequenceEqual(keyword))
        {
            return true;
        }

        Position = at;
        return false;
    }

    /// <summary>
    /// Reads a keyword that must be there.
    /// </summary>
    /// <param name="keyword">The keyword.</param>
    public void ExpectKeyword(ReadOnlySpan<byte> keyword)
    {
        if (!TryReadKeyword(keyword))
        {
            throw PdfStructureException.Malformed("A keyword was expected.");
        }
    }

    /// <summary>
    /// Reads one value. Nesting is kept on an explicit stack bounded by <see cref="PdfLimits.MaxDepth"/>; indirect
    /// references (<c>12 0 R</c>) are recognized in every position and reported to <paramref name="references"/>.
    /// </summary>
    /// <param name="build">Whether to build the value; otherwise the value is only checked and scanned.</param>
    /// <param name="references">Called with the object number and generation of every reference, or <see langword="null"/>.</param>
    /// <returns>The value (<see cref="PdfValue.Null"/> when not built).</returns>
    public PdfValue ReadValue(bool build, Action<int, int>? references = null)
    {
        var stack = new List<Frame>();
        while (true)
        {
            budget.Step();
            var token = Next();
            var top = stack.Count > 0 ? stack[^1] : null;
            if (top is { IsDictionary: true, HasKey: false })
            {
                if (token.Kind == TokenKind.DictionaryClose)
                {
                    stack.RemoveAt(stack.Count - 1);
                    if (Deliver(stack, build ? PdfValue.DictionaryOf(top.Entries!) : null, build) is { } closed)
                    {
                        return closed;
                    }

                    continue;
                }

                if (token.Kind != TokenKind.Name)
                {
                    throw PdfStructureException.Malformed("A dictionary key must be a name.");
                }

                top.HasKey = true;
                if (build)
                {
                    top.Key = DecodeName(token);
                    if (!budget.Tolerant && top.Entries!.ContainsKey(top.Key))
                    {
                        throw PdfStructureException.Malformed("A dictionary holds a key twice.");
                    }
                }

                continue;
            }

            PdfValue? value;
            switch (token.Kind)
            {
                case TokenKind.ArrayOpen or TokenKind.DictionaryOpen:
                    if (stack.Count >= budget.Limits.MaxDepth)
                    {
                        throw PdfStructureException.Limit("Arrays and dictionaries nest too deep.");
                    }

                    stack.Add(token.Kind == TokenKind.DictionaryOpen
                        ? new Frame { IsDictionary = true, Entries = build ? new Dictionary<string, PdfValue>(StringComparer.Ordinal) : null }
                        : new Frame { Items = build ? [] : null });
                    continue;
                case TokenKind.ArrayClose when top is { IsDictionary: false }:
                    stack.RemoveAt(stack.Count - 1);
                    value = build ? PdfValue.ArrayOf(top.Items!) : null;
                    break;
                case TokenKind.Name:
                    value = build ? PdfValue.NameOf(DecodeName(token)) : null;
                    break;
                case TokenKind.Number:
                    value = ReadNumberOrReference(token, references);
                    break;
                case TokenKind.String:
                    value = build ? PdfValue.StringOf(DecodeLiteral(token), token.Start, token.End) : null;
                    break;
                case TokenKind.HexString:
                    value = build ? PdfValue.StringOf(DecodeHex(token), token.Start, token.End) : null;
                    break;
                case TokenKind.Keyword when Is(token, "true"u8):
                    value = PdfValue.True;
                    break;
                case TokenKind.Keyword when Is(token, "false"u8):
                    value = PdfValue.False;
                    break;
                case TokenKind.Keyword when Is(token, "null"u8):
                    value = PdfValue.Null;
                    break;
                case TokenKind.End:
                    throw PdfStructureException.Malformed("The data ends inside a value.");
                default:
                    throw PdfStructureException.Malformed("An unexpected token.");
            }

            if (Deliver(stack, value, build) is { } result)
            {
                return result;
            }
        }
    }

    /// <summary>
    /// Reads what follows the value of an indirect object: <c>endobj</c>, or a stream with its data and then
    /// <c>endstream endobj</c>. The data is found by its length, never by searching for <c>endstream</c>, so nothing
    /// inside the data is ever read as an object.
    /// </summary>
    /// <param name="length">The stream's length, resolved from its dictionary's <c>/Length</c>.</param>
    /// <param name="dataStart">The start of the stream's data.</param>
    /// <param name="dataLength">The length of the stream's data.</param>
    /// <returns>Whether it is a stream.</returns>
    public bool ReadObjectEnd(Func<long> length, out int dataStart, out int dataLength)
    {
        dataStart = -1;
        dataLength = 0;
        if (TryReadKeyword("endobj"u8))
        {
            return false;
        }

        if (!TryReadKeyword("stream"u8))
        {
            throw PdfStructureException.Malformed("An object ends without endobj.");
        }

        // The keyword "stream" is followed by CR LF or LF (a lone CR is tolerated), then the data.
        var at = Position;
        if (at < end && data[at] == '\r')
        {
            at++;
        }

        if (at < end && data[at] == '\n')
        {
            at++;
        }

        if (at == Position)
        {
            throw PdfStructureException.Malformed("The keyword stream is not followed by an end of line.");
        }

        var count = length();
        if (budget.Tolerant && !EndsStream(at, count))
        {
            // As viewers do with a length its writer got wrong (a scanner's image): the data goes to the next endstream.
            var found = data.AsSpan(at, end - at).IndexOf("endstream"u8);
            if (found < 0)
            {
                throw PdfStructureException.Malformed("A stream without endstream.");
            }

            budget.Bytes(found);
            dataStart = at;
            dataLength = found;
            dataLength -= dataLength > 0 && data[at + dataLength - 1] == '\n' ? 1 : 0;
            dataLength -= dataLength > 0 && data[at + dataLength - 1] == '\r' ? 1 : 0;
            Position = at + found + "endstream".Length;
            _ = TryReadKeyword("endobj"u8);
            return true;
        }

        if (count < 0 || count > end - at)
        {
            throw PdfStructureException.Malformed("A stream's length goes past the data.");
        }

        dataStart = at;
        dataLength = (int)count;
        Position = at + (int)count;
        ExpectKeyword("endstream"u8);
        ExpectKeyword("endobj"u8);
        return true;
    }

    /// <summary>
    /// Checks the next tokens as pdf.js reads them ahead (review R6-A01): its parser holds two tokens, so it reads what
    /// follows a trailer or the <c>endobj</c> of an object together with it, and a token it cannot read there — a closing
    /// parenthesis nothing opened, a sign or a point before anything it does not take for the number 0
    /// (<see cref="ReadNumberAhead"/>), a word of more than 128 characters — makes it give up what it was reading: with the
    /// catalog, the page tree or a cross-reference section, the whole cross-reference. The tokens end where its lexer ends
    /// them, which is not always where this parser does (review R6-B03). The position stays.
    /// </summary>
    /// <param name="tokens">How many tokens it reads ahead.</param>
    public void CheckReadAhead(int tokens)
    {
        var at = Position;
        for (var k = 0; k < tokens; k++)
        {
            budget.Step();
            SkipBlank();
            var from = Position;
            ReadAhead();
            budget.Bytes(Position - from);
        }

        Position = at;
    }

    /// <summary>
    /// The value of a hexadecimal digit.
    /// </summary>
    /// <param name="b">The digit.</param>
    /// <returns>The value.</returns>
    private static int HexValue(byte b) => b <= '9' ? b - '0' : (b | 0x20) - 'a' + 10;

    /// <summary>
    /// Tells whether a stream's data ends where its length says: <c>endstream</c> follows, after white space at most.
    /// </summary>
    /// <param name="at">Where the data begins.</param>
    /// <param name="count">The length its dictionary gives.</param>
    /// <returns>Whether the length is right.</returns>
    private bool EndsStream(int at, long count)
    {
        if (count < 0 || count > end - at)
        {
            return false;
        }

        var after = at + (int)count;
        while (after < end && data[after] is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t' or 0 or 0x0C)
        {
            after++;
        }

        return data.AsSpan(after, end - after).StartsWith("endstream"u8);
    }

    /// <summary>
    /// Hands a finished value to the container on the top of the stack.
    /// </summary>
    /// <param name="stack">The open containers.</param>
    /// <param name="value">The value (null when not built).</param>
    /// <param name="build">Whether values are built.</param>
    /// <returns>The value when it is the outermost one, else <see langword="null"/>.</returns>
    private PdfValue? Deliver(List<Frame> stack, PdfValue? value, bool build)
    {
        if (build)
        {
            budget.Value();
        }

        if (stack.Count == 0)
        {
            return value ?? PdfValue.Null;
        }

        var top = stack[^1];
        if (build && ++top.Count > budget.Limits.MaxContainerItems)
        {
            throw PdfStructureException.Limit("An array or dictionary holds too many items.");
        }

        if (top.IsDictionary)
        {
            if (build)
            {
                top.Entries![top.Key!] = value!;
            }

            top.HasKey = false;
            top.Key = null;
        }
        else if (build)
        {
            top.Items!.Add(value!);
        }

        return null;
    }

    /// <summary>
    /// Reads a number, or the reference it starts (<c>12 0 R</c>).
    /// </summary>
    /// <param name="token">The number token.</param>
    /// <param name="references">Called with the object numbers of references.</param>
    /// <returns>The number or the reference.</returns>
    private PdfValue ReadNumberOrReference(Token token, Action<int, int>? references)
    {
        var number = ParseNumber(token);
        if (number.TryInteger(out var objectNumber) && objectNumber is >= 0 and <= int.MaxValue)
        {
            var after = Position;
            if (TryReadInteger(out var generation) && generation is >= 0 and <= ushort.MaxValue && TryReadKeyword("R"u8))
            {
                references?.Invoke((int)objectNumber, (int)generation);
                return PdfValue.ReferenceTo((int)objectNumber, (int)generation);
            }

            Position = after;
        }

        return number;
    }

    /// <summary>
    /// Reads the next token.
    /// </summary>
    /// <returns>The token.</returns>
    private Token Next()
    {
        SkipBlank();
        if (Position >= end)
        {
            return new Token(TokenKind.End, Position, Position);
        }

        var token = Scan();
        budget.Bytes(token.End - token.Start);
        return token;
    }

    /// <summary>
    /// Moves past one token as pdf.js reads it (<see cref="CheckReadAhead"/>).
    /// </summary>
    private void ReadAhead()
    {
        if (Position >= end)
        {
            return;
        }

        var b = data[Position];
        var doubled = Position + 1 < end && data[Position + 1] == b;
        switch (b)
        {
            case (byte)')':
                throw PdfStructureException.Malformed("A parenthesis follows an object or a trailer: pdf.js gives up what it was reading.");
            case (byte)'(':
                var depth = 0;
                do
                {
                    var c = data[Position++];
                    Position += c == '\\' ? 1 : 0;
                    depth += c == '(' ? 1 : c == ')' ? -1 : 0;
                }
                while (depth > 0 && Position < end);
                break;
            case (byte)'<' when !doubled:
                // A hexadecimal string, whatever it holds.
                while (Position < end && data[Position++] != '>')
                {
                    // Passed over.
                }

                break;
            case (byte)'<' or (byte)'>':
                Position += doubled ? 2 : 1;
                break;
            case (byte)'/':
                Position++;
                SkipRegular();
                break;
            case var delimiter when IsDelimiter(delimiter):
                Position++;
                break;
            case (byte)'+' or (byte)'-' or (byte)'.' or (>= (byte)'0' and <= (byte)'9'):
                ReadNumberAhead();
                break;
            default:
                ReadWordAhead();
                break;
        }
    }

    /// <summary>
    /// Moves past a word as pdf.js reads it (<see cref="CheckReadAhead"/>): a control or non-ASCII byte before a printable
    /// one is a word of its own.
    /// </summary>
    private void ReadWordAhead()
    {
        var from = Position;
        var alone = data[from] is < 0x20 or > 0x7f;
        if (alone && from + 1 < end && data[from + 1] is >= 0x20 and <= 0x7f)
        {
            Position++;
            return;
        }

        SkipRegular();
        if (Position - from > MaxWordLength)
        {
            throw PdfStructureException.Malformed("A word too long follows an object or a trailer: pdf.js gives up what it was reading.");
        }
    }

    /// <summary>
    /// Moves past a number as <c>Lexer.getNumber</c> of pdf.js 6.5 reads it (<see cref="CheckReadAhead"/>, review R6-B03):
    /// a sign (<c>-</c>, <c>--</c> or <c>+</c>), line breaks after it, a point, then a digit. Without the digit it reads 0
    /// before a space, a tab, a line break, <c>(</c>, <c>&lt;</c> or the end of the file, and gives up before anything
    /// else, a NUL, a form feed and the other delimiters included. After the digit it passes over digits, minus signs and
    /// one point; whatever stands there is the next token (<c>1.2.x</c> is <c>1.2</c> and a broken <c>.x</c>).
    /// </summary>
    private void ReadNumberAhead()
    {
        if (data[Position] is (byte)'+' or (byte)'-')
        {
            var doubled = data[Position] == '-' && Position + 1 < end && data[Position + 1] == '-';
            Position += doubled ? 2 : 1;
            while (Position < end && data[Position] is (byte)'\n' or (byte)'\r')
            {
                Position++;
            }
        }

        var point = Position < end && data[Position] == '.';
        Position += point ? 1 : 0;
        if (Position >= end || !char.IsAsciiDigit((char)data[Position]))
        {
            // A part read that ends before the file does says nothing of what a viewer finds next: refused.
            var zero = Position < end
                ? data[Position] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'(' or (byte)'<'
                : end == data.Length;
            if (!zero)
            {
                throw PdfStructureException.Malformed("A broken number follows an object or a trailer: pdf.js gives up what it was reading.");
            }

            return;
        }

        while (Position < end && (char.IsAsciiDigit((char)data[Position]) || data[Position] == '-' || (data[Position] == '.' && !point)))
        {
            point |= data[Position] == '.';
            Position++;
        }
    }

    /// <summary>
    /// Scans the token at the position (blanks already skipped).
    /// </summary>
    /// <returns>The token.</returns>
    private Token Scan()
    {
        var from = Position;
        var b = data[Position];
        switch (b)
        {
            case (byte)'[':
                Position++;
                return new Token(TokenKind.ArrayOpen, from, Position);
            case (byte)']':
                Position++;
                return new Token(TokenKind.ArrayClose, from, Position);
            case (byte)'<' when Position + 1 < end && data[Position + 1] == '<':
                Position += 2;
                return new Token(TokenKind.DictionaryOpen, from, Position);
            case (byte)'>' when Position + 1 < end && data[Position + 1] == '>':
                Position += 2;
                return new Token(TokenKind.DictionaryClose, from, Position);
            case (byte)'<':
                SkipHex();
                return new Token(TokenKind.HexString, from, Position);
            case (byte)'(':
                SkipLiteral();
                return new Token(TokenKind.String, from, Position);
            case (byte)'/':
                Position++;
                SkipRegular();
                return new Token(TokenKind.Name, from, Position);
            case (byte)')' or (byte)'>' or (byte)'{' or (byte)'}':
                throw PdfStructureException.Malformed("An unexpected delimiter.");
            default:
                SkipRegular();
                return new Token(b is (byte)'+' or (byte)'-' or (byte)'.' or (>= (byte)'0' and <= (byte)'9') ? TokenKind.Number : TokenKind.Keyword, from, Position);
        }
    }

    /// <summary>
    /// Moves past a run of regular characters.
    /// </summary>
    private void SkipRegular()
    {
        while (Position < end && !IsWhite(data[Position]) && !IsDelimiter(data[Position]))
        {
            Position++;
        }
    }

    /// <summary>
    /// Moves past a hexadecimal string, checking its characters.
    /// </summary>
    private void SkipHex()
    {
        Position++;
        while (Position < end && data[Position] != '>')
        {
            if (!IsWhite(data[Position]) && !char.IsAsciiHexDigit((char)data[Position]))
            {
                throw PdfStructureException.Malformed("A hexadecimal string holds another character.");
            }

            Position++;
        }

        if (Position >= end)
        {
            throw PdfStructureException.Malformed("A hexadecimal string does not end.");
        }

        Position++;
    }

    /// <summary>
    /// Moves past a literal string: balanced parentheses, escapes.
    /// </summary>
    private void SkipLiteral()
    {
        var depth = 0;
        while (Position < end)
        {
            var b = data[Position++];
            if (b == '\\')
            {
                Position++;
            }
            else if (b == '(')
            {
                depth++;
            }
            else if (b == ')' && --depth == 0)
            {
                return;
            }
        }

        throw PdfStructureException.Malformed("A literal string does not end.");
    }

    /// <summary>
    /// Tells whether a keyword token is the given one.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Whether it is.</returns>
    private bool Is(Token token, ReadOnlySpan<byte> keyword) => data.AsSpan(token.Start, token.End - token.Start).SequenceEqual(keyword);

    /// <summary>
    /// Parses a number token: an optional sign, digits and at most one decimal point.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The number.</returns>
    private PdfValue ParseNumber(Token token)
    {
        var text = data.AsSpan(token.Start, token.End - token.Start);
        if (text.Length > MaxNumberLength)
        {
            throw PdfStructureException.Malformed("A number is too long.");
        }

        Span<char> chars = stackalloc char[text.Length];
        var digits = 0;
        var points = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = (char)text[i];
            if (char.IsAsciiDigit(c))
            {
                digits++;
            }
            else if (c == '.')
            {
                points++;
            }
            else if (i > 0 || c is not ('+' or '-'))
            {
                throw PdfStructureException.Malformed("A number holds another character.");
            }

            chars[i] = c;
        }

        if (digits == 0 || points > 1
            || !decimal.TryParse(chars, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw PdfStructureException.Malformed("A number cannot be read.");
        }

        return PdfValue.NumberOf(value, points == 0);
    }

    /// <summary>
    /// Decodes a name token: <c>#xx</c> stands for the byte of two hexadecimal digits (ISO 32000-2 §7.3.5), so
    /// <c>/Pag#65</c> is <c>/Page</c> as for every viewer.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The name, each byte as a Latin-1 character.</returns>
    private string DecodeName(Token token)
    {
        budget.Strings(token.End - token.Start);
        var raw = data.AsSpan(token.Start + 1, token.End - token.Start - 1);
        if (raw.IndexOf((byte)'#') < 0)
        {
            return Encoding.Latin1.GetString(raw);
        }

        var name = new char[raw.Length];
        var length = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] != '#')
            {
                name[length++] = (char)raw[i];
                continue;
            }

            if (i + 2 >= raw.Length || !char.IsAsciiHexDigit((char)raw[i + 1]) || !char.IsAsciiHexDigit((char)raw[i + 2]))
            {
                throw PdfStructureException.Malformed("A name holds a broken # escape.");
            }

            var value = (HexValue(raw[i + 1]) << 4) | HexValue(raw[i + 2]);
            if (value == 0)
            {
                throw PdfStructureException.Malformed("A name holds a NUL byte.");
            }

            name[length++] = (char)value;
#pragma warning disable S127 // The two digits of the escape are read.
            i += 2;
#pragma warning restore S127
        }

        return new string(name, 0, length);
    }

    /// <summary>
    /// Decodes a literal string (ISO 32000-2 §7.3.4.2): escapes, octal codes, line continuations, ends of line read as
    /// a line feed. Its bytes are counted against <see cref="PdfLimits.MaxStringBytes"/> before anything is allocated.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The bytes.</returns>
    private byte[] DecodeLiteral(Token token)
    {
        budget.Strings(token.End - token.Start);
        var bytes = new byte[Math.Max(token.End - token.Start - 2, 0)];
        var length = 0;
        var at = token.Start + 1;
        var last = token.End - 1;
        while (at < last)
        {
            var b = data[at++];
            if (b == '\r')
            {
                if (at < last && data[at] == '\n')
                {
                    at++;
                }

                bytes[length++] = (byte)'\n';
                continue;
            }

            if (b != '\\')
            {
                bytes[length++] = b;
                continue;
            }

            var e = data[at++];
            switch (e)
            {
                case (byte)'n':
                    bytes[length++] = (byte)'\n';
                    break;
                case (byte)'r':
                    bytes[length++] = (byte)'\r';
                    break;
                case (byte)'t':
                    bytes[length++] = (byte)'\t';
                    break;
                case (byte)'b':
                    bytes[length++] = (byte)'\b';
                    break;
                case (byte)'f':
                    bytes[length++] = (byte)'\f';
                    break;
                case (byte)'\r':
                    if (at < last && data[at] == '\n')
                    {
                        at++;
                    }

                    break;
                case (byte)'\n':
                    break;
                case >= (byte)'0' and <= (byte)'7':
                    var code = e - '0';
                    for (var digits = 1; digits < 3 && at < last && data[at] is >= (byte)'0' and <= (byte)'7'; digits++)
                    {
                        code = (code * 8) + (data[at++] - '0');
                    }

                    bytes[length++] = (byte)code;
                    break;
                default:
                    bytes[length++] = e;
                    break;
            }
        }

        return length == bytes.Length ? bytes : bytes.AsSpan(0, length).ToArray();
    }

    /// <summary>
    /// Decodes a hexadecimal string; a missing last digit is zero. Its bytes are counted against
    /// <see cref="PdfLimits.MaxStringBytes"/> before anything is allocated.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The bytes.</returns>
    private byte[] DecodeHex(Token token)
    {
        budget.Strings(token.End - token.Start);
        var bytes = new List<byte>((token.End - token.Start) / 2);
        var high = -1;
        for (var at = token.Start + 1; at < token.End - 1; at++)
        {
            if (IsWhite(data[at]))
            {
                continue;
            }

            var digit = HexValue(data[at]);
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

        return [.. bytes];
    }

    /// <summary>
    /// A token: its kind and where it lies.
    /// </summary>
    /// <param name="Kind">The kind.</param>
    /// <param name="Start">The first byte.</param>
    /// <param name="End">The byte after the last.</param>
    private readonly record struct Token(TokenKind Kind, int Start, int End);

    /// <summary>
    /// An open array or dictionary.
    /// </summary>
    private sealed class Frame
    {
        /// <summary>Gets a value indicating whether it is a dictionary.</summary>
        public bool IsDictionary { get; init; }

        /// <summary>Gets the items of an array being built.</summary>
        public List<PdfValue>? Items { get; init; }

        /// <summary>Gets the entries of a dictionary being built.</summary>
        public Dictionary<string, PdfValue>? Entries { get; init; }

        /// <summary>Gets or sets a value indicating whether a dictionary's key was read and its value is next.</summary>
        public bool HasKey { get; set; }

        /// <summary>Gets or sets the key whose value is next.</summary>
        public string? Key { get; set; }

        /// <summary>Gets or sets the items delivered so far.</summary>
        public int Count { get; set; }
    }
}
