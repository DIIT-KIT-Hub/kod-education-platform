namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One indirect object of a PDF: its number, generation and value, and where it lies (its header in the file, or its
/// place inside an object stream).
/// </summary>
/// <param name="Number">The object number.</param>
/// <param name="Generation">The generation.</param>
/// <param name="Value">The value (a stream's dictionary for a stream).</param>
internal sealed record PdfObject(int Number, int Generation, PdfValue Value)
{
    /// <summary>Gets the offset of its header in the file, or -1 inside an object stream.</summary>
    public int Offset { get; init; } = -1;

    /// <summary>
    /// Gets the byte after it as read: after <c>endobj</c> when its value was built, after the value when it was only
    /// scanned, or -1 inside an object stream.
    /// </summary>
    public int End { get; init; } = -1;

    /// <summary>Gets a value indicating whether it is a stream.</summary>
    public bool IsStream { get; init; }

    /// <summary>Gets where a stream's data starts in the file.</summary>
    public int DataStart { get; init; } = -1;

    /// <summary>Gets the length of a stream's data.</summary>
    public int DataLength { get; init; }

    /// <summary>Gets the number of the object stream holding it, or -1.</summary>
    public int Container { get; init; } = -1;

    /// <summary>Gets its index inside the object stream holding it, or -1.</summary>
    public int Index { get; init; } = -1;

    /// <summary>Gets the value of its <c>/Type</c>, decoded.</summary>
    public string? Type => Value.NameAt("Type");

    /// <summary>
    /// Reads an indirect object at the parser's position: <c>12 0 obj</c>, the value and, when the value is built,
    /// <c>endobj</c> or the stream with its data (found by its length).
    /// </summary>
    /// <param name="parser">The parser, at the object's header.</param>
    /// <param name="build">Whether to build the value; otherwise only its references are scanned and the end is not read.</param>
    /// <param name="references">Called with the numbers and generations the object refers to, or <see langword="null"/>.</param>
    /// <param name="length">Resolves a stream's <c>/Length</c>.</param>
    /// <returns>The object.</returns>
    public static PdfObject Read(PdfParser parser, bool build, Action<int, int>? references, Func<PdfValue?, long> length)
    {
        ArgumentNullException.ThrowIfNull(parser);
        parser.SkipBlank();
        var offset = parser.Position;
        if (!parser.TryReadObjectHeader(out var number, out var generation))
        {
            throw PdfStructureException.Malformed("No object header where the cross-reference points.");
        }

        var value = parser.ReadValue(build, references);
        if (!build)
        {
            return new PdfObject(number, generation, value) { Offset = offset, End = parser.Position };
        }

        var isStream = parser.ReadObjectEnd(
            () => value.IsDictionary ? length(value["Length"]) : throw PdfStructureException.Malformed("A stream without a dictionary."),
            out var dataStart,
            out var dataLength);
        return new PdfObject(number, generation, value)
        {
            Offset = offset,
            End = parser.Position,
            IsStream = isStream,
            DataStart = dataStart,
            DataLength = dataLength,
        };
    }
}
