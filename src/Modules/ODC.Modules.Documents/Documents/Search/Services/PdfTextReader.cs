using System.Numerics;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// Reads the text a PDF shows, page by page in the order it is drawn, with the bounded reader the signatures are checked with
/// (<see cref="PdfFile"/>: depth, values, inflated bytes, memory and a deadline). A scan has no text here: its
/// words are recognized by the processing service (<see cref="ScanIndexer"/>). A font that does not tell what its codes stand
/// for gives none either.
/// </summary>
internal sealed class PdfTextReader
{
    /// <summary>
    /// How deep forms may be drawn inside forms.
    /// </summary>
    private const int MaxFormDepth = 8;

    /// <summary>
    /// The most states kept by <c>q</c>.
    /// </summary>
    private const int MaxStates = 256;

    /// <summary>
    /// The most operands kept for one operator; those after them are left out.
    /// </summary>
    private const int MaxOperands = 50_000;

    /// <summary>
    /// The gap between two characters that parts words, in parts of the font's size.
    /// </summary>
    private const float WordGap = 0.17f;

    /// <summary>
    /// How far a character stands above or below the line to be on another one, in parts of the font's size.
    /// </summary>
    private const float LineGap = 0.4f;

    /// <summary>
    /// The gap between two characters of a line that parts the cells of a table, in parts of the font's size.
    /// </summary>
    private const float CellGap = 1.5f;

    /// <summary>
    /// The budget of the file.
    /// </summary>
    private readonly PdfBudget _budget;

    /// <summary>
    /// The file.
    /// </summary>
    private readonly PdfFile _file;

    /// <summary>
    /// Where the text goes.
    /// </summary>
    private readonly TextCollector _text;

    /// <summary>
    /// The fonts met, by their dictionaries.
    /// </summary>
    private readonly Dictionary<PdfValue, PdfTextFont> _fonts = [];

    /// <summary>
    /// The decoded forms, by their numbers: one drawn on every page is inflated once.
    /// </summary>
    private readonly Dictionary<int, byte[]> _forms = [];

    /// <summary>
    /// How many pages were met.
    /// </summary>
    private int _pages;

    /// <summary>
    /// Where the last character ended on the page, or <see langword="null"/> before the first one.
    /// </summary>
    private Vector2? _pen;

    /// <summary>
    /// Why the first page that could not be read could not.
    /// </summary>
    private PdfStructureException? _firstBroken;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfTextReader"/> class.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="budget">Its budget.</param>
    /// <param name="text">Where the text goes.</param>
    private PdfTextReader(PdfFile file, PdfBudget budget, TextCollector text)
    {
        _file = file;
        _budget = budget;
        _text = text;
    }

    /// <summary>
    /// Reads the text of a file.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="text">Where the text goes.</param>
    /// <param name="limits">The limits of the reader.</param>
    /// <param name="pages">How many pages were met.</param>
    /// <returns>Whether the whole file was read; <see langword="false"/> when it went beyond the limits after some text.</returns>
    /// <exception cref="TextExtractionException">Nothing of the file can be read.</exception>
    public static bool Read(byte[] content, TextCollector text, PdfLimits limits, out int pages)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(limits);
        pages = 0;
        PdfTextReader? reader = null;
        try
        {
            var budget = new PdfBudget(limits) { Tolerant = true };
            var file = PdfFile.Read(content, content.Length, budget);
            if (!file.Unlock())
            {
                throw new TextExtractionException("The file is encrypted.") { Code = TextFailureCodes.Encrypted };
            }

            reader = new PdfTextReader(file, budget, text);
            var broken = reader.ReadPages();
            pages = reader._pages;
            if (broken > 0 && text.IsEmpty)
            {
                throw new TextExtractionException($"{broken} pages cannot be read.", reader._firstBroken!);
            }

            return true;
        }
        catch (PdfStructureException exception) when (exception.TooComplex && !text.IsEmpty)
        {
            pages = reader?._pages ?? 0;
            return false;
        }
        catch (PdfStructureException exception)
        {
            throw new TextExtractionException("The file cannot be read.", exception)
            {
                Code = exception.TooComplex ? TextFailureCodes.TooComplex : TextFailureCodes.Damaged,
            };
        }
    }

    /// <summary>
    /// The numbers of an operator.
    /// </summary>
    /// <param name="operands">Its operands.</param>
    /// <param name="index">Which of them.</param>
    /// <returns>The number, or 0 when it is missing.</returns>
    private static double NumberAt(List<PdfToken> operands, int index)
        => index < operands.Count && operands[index].Kind == PdfTokenKind.Number ? operands[index].Number : 0;

    /// <summary>
    /// The matrix of an operator's six operands.
    /// </summary>
    /// <param name="operands">The operands.</param>
    /// <returns>The matrix.</returns>
    private static Matrix3x2 MatrixOf(List<PdfToken> operands) => new(
        (float)NumberAt(operands, 0),
        (float)NumberAt(operands, 1),
        (float)NumberAt(operands, 2),
        (float)NumberAt(operands, 3),
        (float)NumberAt(operands, 4),
        (float)NumberAt(operands, 5));

    /// <summary>
    /// Reads the pages in their order. One that cannot be read is left out.
    /// </summary>
    /// <returns>How many pages could not be read.</returns>
    private int ReadPages()
    {
        var broken = 0;
        var visited = new HashSet<PdfValue>();
        var left = new Stack<(PdfValue Node, PdfValue? Resources)>();
        if (_file.Resolve(_file.Resolve(_file.Trailer["Root"])?["Pages"]) is { IsDictionary: true } root)
        {
            left.Push((root, null));
        }

        while (left.Count > 0 && !_text.IsFull)
        {
            _budget.Step();
            var (node, inherited) = left.Pop();
            if (!visited.Add(node))
            {
                continue;
            }

            try
            {
                var resources = _file.Resolve(node["Resources"]) is { IsDictionary: true } own ? own : inherited;
                if (_file.Resolve(node["Kids"]) is { IsArray: true } kids)
                {
                    foreach (var kid in kids.Items.Reverse())
                    {
                        if (_file.Resolve(kid) is { IsDictionary: true } child)
                        {
                            left.Push((child, resources));
                        }
                    }
                }
                else
                {
                    _pages++;
                    ReadPage(node, resources);
                }
            }
            catch (PdfStructureException exception) when (!exception.TooComplex)
            {
                broken++;
                _firstBroken ??= exception;
            }

            _pen = null;
            _text.Line();
        }

        return broken;
    }

    /// <summary>
    /// Reads a page: its content streams are one content.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="resources">Its resources.</param>
    private void ReadPage(PdfValue page, PdfValue? resources)
    {
        var contents = page["Contents"];
        var parts = _file.Resolve(contents) is { IsArray: true } list ? list.Items : contents is null ? [] : [contents];
        using var content = new MemoryStream();
        foreach (var part in parts)
        {
            if (part.IsReference && _file.Get(part.ObjectNumber) is { IsStream: true } stream)
            {
                content.Write(_file.Decode(stream));
                content.WriteByte((byte)'\n');
            }
        }

        ReadContent(content.ToArray(), resources, new PdfTextState(), 0);
    }

    /// <summary>
    /// Follows the operators of a content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="resources">The resources it names.</param>
    /// <param name="state">The state it begins with.</param>
    /// <param name="depth">How many forms it is drawn inside.</param>
    private void ReadContent(byte[] content, PdfValue? resources, PdfTextState state, int depth)
    {
        var lexer = new PdfContentLexer(content, _budget);
        var states = new Stack<PdfTextState>();
        var operands = new List<PdfToken>();
        var line = Matrix3x2.Identity;
        var glyph = Matrix3x2.Identity;
        while (!_text.IsFull)
        {
            var token = lexer.Next();
            if (token.Kind == PdfTokenKind.End)
            {
                return;
            }

            if (token.Kind != PdfTokenKind.Operator)
            {
                // The items of an array stand among the operands: only TJ has one, and it takes them all.
                if (token.Kind is PdfTokenKind.Number or PdfTokenKind.String or PdfTokenKind.Name && operands.Count < MaxOperands)
                {
                    operands.Add(token);
                }

                continue;
            }

            switch (token.Text)
            {
                case "q" when states.Count < MaxStates:
                    states.Push(state);
                    break;
                case "Q" when states.Count > 0:
                    state = states.Pop();
                    break;
                case "cm":
                    state.Page = MatrixOf(operands) * state.Page;
                    break;
                case "BT":
                    line = glyph = Matrix3x2.Identity;
                    break;
                case "Tf":
                    state.Font = FontOf(resources, operands);
                    state.Size = NumberAt(operands, 1);
                    break;
                case "Tc":
                    state.CharacterSpacing = NumberAt(operands, 0);
                    break;
                case "Tw":
                    state.WordSpacing = NumberAt(operands, 0);
                    break;
                case "Tz":
                    state.Scale = NumberAt(operands, 0) / 100;
                    break;
                case "TL":
                    state.Leading = NumberAt(operands, 0);
                    break;
                case "Td" or "TD":
                    state.Leading = token.Text == "TD" ? -NumberAt(operands, 1) : state.Leading;
                    line = glyph = Matrix3x2.CreateTranslation((float)NumberAt(operands, 0), (float)NumberAt(operands, 1)) * line;
                    break;
                case "Tm":
                    line = glyph = MatrixOf(operands);
                    break;
                case "T*" or "'" or "\"":
                    if (token.Text == "\"")
                    {
                        state.WordSpacing = NumberAt(operands, 0);
                        state.CharacterSpacing = NumberAt(operands, 1);
                    }

                    line = glyph = Matrix3x2.CreateTranslation(0, (float)-state.Leading) * line;
                    glyph = Show(operands, state, glyph, moves: false);
                    break;
                case "Tj" or "TJ":
                    glyph = Show(operands, state, glyph, moves: token.Text == "TJ");
                    break;
                case "Do" when depth < MaxFormDepth:
                    ReadForm(operands, resources, state, depth);
                    break;
                case "ID":
                    lexer.SkipImage();
                    break;
                default:
                    break;
            }

            operands.Clear();
        }
    }

    /// <summary>
    /// Finds the font an operator names.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="operands">The operands.</param>
    /// <returns>The font, or <see langword="null"/> when there is none of that name.</returns>
    private PdfTextFont? FontOf(PdfValue? resources, List<PdfToken> operands)
    {
        if (operands.Count == 0 || _file.Resolve(_file.Resolve(resources?["Font"])?[operands[0].Text]) is not { IsDictionary: true } dictionary)
        {
            return null;
        }

        if (!_fonts.TryGetValue(dictionary, out var font))
        {
            font = new PdfTextFont(_file, dictionary, _budget);
            _fonts[dictionary] = font;
        }

        return font;
    }

    /// <summary>
    /// Reads a form an operator draws (an image is none).
    /// </summary>
    /// <param name="operands">The operands.</param>
    /// <param name="resources">The resources that name it.</param>
    /// <param name="state">The state it is drawn in.</param>
    /// <param name="depth">How many forms draw it.</param>
    private void ReadForm(List<PdfToken> operands, PdfValue? resources, PdfTextState state, int depth)
    {
        if (operands.Count == 0
            || _file.Resolve(resources?["XObject"])?[operands[0].Text] is not { IsReference: true } reference
            || _file.Get(reference.ObjectNumber) is not { IsStream: true } form
            || form.Value.NameAt("Subtype") != "Form")
        {
            return;
        }

        if (!_forms.TryGetValue(reference.ObjectNumber, out var content))
        {
            content = _file.Decode(form);
            _forms[reference.ObjectNumber] = content;
        }

        if (_file.Resolve(form.Value["Matrix"]) is { IsArray: true, Items.Count: 6 } matrix)
        {
            var numbers = matrix.Items.Select(item => new PdfToken(PdfTokenKind.Number, Number: (double)(_file.Resolve(item)?.Number ?? 0))).ToList();
            state.Page = MatrixOf(numbers) * state.Page;
        }

        ReadContent(content, _file.Resolve(form.Value["Resources"]) is { IsDictionary: true } own ? own : resources, state, depth + 1);
    }

    /// <summary>
    /// Takes the text of the strings an operator shows; a gap between two characters, or another line, parts words.
    /// </summary>
    /// <param name="operands">The operands.</param>
    /// <param name="state">The state.</param>
    /// <param name="glyph">The matrix of the next character.</param>
    /// <param name="moves">Whether the numbers among the operands move the pen.</param>
    /// <returns>The matrix after the last character.</returns>
    private Matrix3x2 Show(List<PdfToken> operands, PdfTextState state, Matrix3x2 glyph, bool moves)
    {
        if (state.Font is not { } font)
        {
            return glyph;
        }

        foreach (var operand in operands)
        {
            if (operand.Bytes is null)
            {
                if (moves)
                {
                    glyph = Moved(glyph, -operand.Number / 1000 * state.Size * state.Scale);
                }

                continue;
            }

            foreach (var character in font.Read(operand.Bytes))
            {
                _budget.Step();
                Part(glyph * state.Page, state.Size);
                _text.Append(character.Text);
                var advance = (character.Width * state.Size) + state.CharacterSpacing + (character.IsWordSpace ? state.WordSpacing : 0);
                glyph = Moved(glyph, advance * state.Scale);
                _pen = Vector2.Transform(Vector2.Zero, glyph * state.Page);
                if (_text.IsFull)
                {
                    return glyph;
                }
            }
        }

        return glyph;

        static Matrix3x2 Moved(Matrix3x2 matrix, double by) => Matrix3x2.CreateTranslation((float)by, 0) * matrix;
    }

    /// <summary>
    /// Ends the word when the next character does not follow the last one closely.
    /// </summary>
    /// <param name="matrix">The matrix of the next character on the page.</param>
    /// <param name="size">The size of the font.</param>
    private void Part(Matrix3x2 matrix, double size)
    {
        if (_pen is not { } pen)
        {
            return;
        }

        var along = Vector2.TransformNormal(new Vector2((float)Math.Abs(size), 0), matrix);
        var em = along.Length();
        if (em is not > 0)
        {
            return;
        }

        var direction = along / em;
        var gap = Vector2.Transform(Vector2.Zero, matrix) - pen;
        var ahead = Vector2.Dot(gap, direction) / em;
        var aside = Math.Abs((gap.X * direction.Y) - (gap.Y * direction.X)) / em;
        if (aside > LineGap)
        {
            _text.Line();
        }
        else if (ahead is > CellGap or < -LineGap)
        {
            _text.Cell();
        }
        else if (ahead > WordGap)
        {
            _text.Space();
        }
    }
}
