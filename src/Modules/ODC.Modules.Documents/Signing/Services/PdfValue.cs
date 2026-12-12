namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One object of the PDF syntax as a viewer reads it: names with their <c>#xx</c> escapes decoded, strings with their
/// escapes decoded (a literal and a hexadecimal string of the same bytes are the same value), numbers by their value,
/// dictionaries without duplicate keys (<see cref="PdfParser"/> refuses them). Two values are compared with
/// <see cref="Same"/>.
/// </summary>
internal sealed class PdfValue
{
    /// <summary>
    /// No items.
    /// </summary>
    private static readonly PdfValue[] NoItems = [];

    /// <summary>
    /// No entries.
    /// </summary>
    private static readonly Dictionary<string, PdfValue> NoEntries = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfValue"/> class.
    /// </summary>
    /// <param name="kind">The kind.</param>
    private PdfValue(PdfValueKind kind) => Kind = kind;

    /// <summary>Gets the null object.</summary>
    public static PdfValue Null { get; } = new(PdfValueKind.Null);

    /// <summary>Gets the boolean <c>true</c>.</summary>
    public static PdfValue True { get; } = new(PdfValueKind.Boolean) { Boolean = true };

    /// <summary>Gets the boolean <c>false</c>.</summary>
    public static PdfValue False { get; } = new(PdfValueKind.Boolean);

    /// <summary>Gets the kind.</summary>
    public PdfValueKind Kind { get; }

    /// <summary>Gets a value indicating whether a boolean is true.</summary>
    public bool Boolean { get; private init; }

    /// <summary>Gets the value of a number.</summary>
    public decimal Number { get; private init; }

    /// <summary>Gets a value indicating whether a number was written as an integer (without a decimal point).</summary>
    public bool IsInteger { get; private init; }

    /// <summary>Gets the decoded name (each byte as a Latin-1 character), without its slash.</summary>
    public string Name { get; private init; } = string.Empty;

    /// <summary>Gets the decoded bytes of a string.</summary>
    public byte[] Bytes { get; private init; } = [];

    /// <summary>Gets where a string starts in the data it was read from (its opening delimiter).</summary>
    public int Start { get; private init; } = -1;

    /// <summary>Gets where a string ends in the data it was read from (right after its closing delimiter).</summary>
    public int End { get; private init; } = -1;

    /// <summary>Gets the object number of a reference.</summary>
    public int ObjectNumber { get; private init; }

    /// <summary>Gets the generation of a reference.</summary>
    public int Generation { get; private init; }

    /// <summary>Gets the items of an array.</summary>
    public IReadOnlyList<PdfValue> Items { get; private init; } = NoItems;

    /// <summary>Gets the entries of a dictionary.</summary>
    public IReadOnlyDictionary<string, PdfValue> Entries { get; private init; } = NoEntries;

    /// <summary>Gets a value indicating whether it is a dictionary.</summary>
    public bool IsDictionary => Kind == PdfValueKind.Dictionary;

    /// <summary>Gets a value indicating whether it is an array.</summary>
    public bool IsArray => Kind == PdfValueKind.Array;

    /// <summary>Gets a value indicating whether it is a reference.</summary>
    public bool IsReference => Kind == PdfValueKind.Reference;

    /// <summary>
    /// Gets an entry of a dictionary.
    /// </summary>
    /// <param name="key">The key, without its slash.</param>
    /// <returns>The value, or <see langword="null"/> when there is none (or this is no dictionary).</returns>
    public PdfValue? this[string key] => Entries.GetValueOrDefault(key);

    /// <summary>
    /// Makes a number.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="isInteger">Whether it was written as an integer.</param>
    /// <returns>The number.</returns>
    public static PdfValue NumberOf(decimal value, bool isInteger) => new(PdfValueKind.Number) { Number = value, IsInteger = isInteger };

    /// <summary>
    /// Makes a name.
    /// </summary>
    /// <param name="name">The decoded name.</param>
    /// <returns>The name.</returns>
    public static PdfValue NameOf(string name) => new(PdfValueKind.Name) { Name = name };

    /// <summary>
    /// Makes a string.
    /// </summary>
    /// <param name="bytes">The decoded bytes.</param>
    /// <param name="start">Where it starts in its data.</param>
    /// <param name="end">Where it ends in its data.</param>
    /// <returns>The string.</returns>
    public static PdfValue StringOf(byte[] bytes, int start, int end) => new(PdfValueKind.String) { Bytes = bytes, Start = start, End = end };

    /// <summary>
    /// Makes a reference.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>The reference.</returns>
    public static PdfValue ReferenceTo(int number, int generation) => new(PdfValueKind.Reference) { ObjectNumber = number, Generation = generation };

    /// <summary>
    /// Makes an array.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The array.</returns>
    public static PdfValue ArrayOf(List<PdfValue> items) => new(PdfValueKind.Array) { Items = items };

    /// <summary>
    /// Makes a dictionary.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The dictionary.</returns>
    public static PdfValue DictionaryOf(Dictionary<string, PdfValue> entries) => new(PdfValueKind.Dictionary) { Entries = entries };

    /// <summary>
    /// Compares two values as a viewer sees them: the same kind and the same content (numbers by value, strings by their
    /// decoded bytes, names decoded, arrays item by item, dictionaries entry by entry). Two absent values are the same.
    /// The depth is bounded by the parser's limit; every value compared and every byte of a string or name counts
    /// against the budget of the check (review R3-W02: the rules of an update compared the same large values once per
    /// revision, outside the deadline).
    /// </summary>
    /// <param name="a">One value.</param>
    /// <param name="b">The other value.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool Same(PdfValue? a, PdfValue? b, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        budget.Step();
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null || a.Kind != b.Kind)
        {
            return false;
        }

        switch (a.Kind)
        {
            case PdfValueKind.Null:
                return true;
            case PdfValueKind.Boolean:
                return a.Boolean == b.Boolean;
            case PdfValueKind.Number:
                return a.Number == b.Number;
            case PdfValueKind.String:
                budget.Bytes(a.Bytes.Length);
                return a.Bytes.AsSpan().SequenceEqual(b.Bytes);
            case PdfValueKind.Name:
                budget.Bytes(a.Name.Length);
                return string.Equals(a.Name, b.Name, StringComparison.Ordinal);
            case PdfValueKind.Reference:
                return a.ObjectNumber == b.ObjectNumber && a.Generation == b.Generation;
            case PdfValueKind.Array:
                if (a.Items.Count != b.Items.Count)
                {
                    return false;
                }

                for (var i = 0; i < a.Items.Count; i++)
                {
                    if (!Same(a.Items[i], b.Items[i], budget))
                    {
                        return false;
                    }
                }

                return true;
            default:
                if (a.Entries.Count != b.Entries.Count)
                {
                    return false;
                }

                foreach (var (key, value) in a.Entries)
                {
                    if (!Same(value, b.Entries.GetValueOrDefault(key), budget))
                    {
                        return false;
                    }
                }

                return true;
        }
    }

    /// <summary>
    /// Reads a name entry of a dictionary.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The decoded name, or <see langword="null"/> when the entry is absent or no name.</returns>
    public string? NameAt(string key) => this[key] is { Kind: PdfValueKind.Name } name ? name.Name : null;

    /// <summary>
    /// Reads an integer: a number written without a decimal point that fits a 64-bit integer.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>Whether it is one.</returns>
    public bool TryInteger(out long value)
    {
        if (Kind == PdfValueKind.Number && IsInteger && Number >= long.MinValue && Number <= long.MaxValue)
        {
            value = (long)Number;
            return true;
        }

        value = 0;
        return false;
    }
}
