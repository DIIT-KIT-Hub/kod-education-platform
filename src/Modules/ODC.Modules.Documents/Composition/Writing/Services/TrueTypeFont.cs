using System.Buffers.Binary;

namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// Reads what a PDF needs of a TrueType font of the cabinet itself (never of an uploaded one): the glyphs of characters
/// (<c>cmap</c>, format 4), their widths and the measures of the letters.
/// </summary>
internal sealed class TrueTypeFont : IPdfFont
{
    /// <summary>
    /// The bytes of the font.
    /// </summary>
    private readonly byte[] _data;

    /// <summary>
    /// The glyphs by characters.
    /// </summary>
    private readonly Dictionary<int, ushort> _glyphs = [];

    /// <summary>
    /// The widths by glyphs.
    /// </summary>
    private readonly int[] _widths;

    /// <summary>
    /// How many units the size of the text has.
    /// </summary>
    private readonly int _units;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrueTypeFont"/> class.
    /// </summary>
    /// <param name="name">The name the PDF gives it.</param>
    /// <param name="isBold">Whether it is a bold one.</param>
    /// <param name="data">The bytes of the font.</param>
    public TrueTypeFont(string name, bool isBold, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Name = name;
        IsBold = isBold;
        _data = data;

        var tables = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < U16(4); i++)
        {
            var record = 12 + (i * 16);
            tables[System.Text.Encoding.ASCII.GetString(data, record, 4)] = (int)U32(record + 8);
        }

        var head = tables["head"];
        _units = U16(head + 18);
        Box = [Scale(S16(head + 36)), Scale(S16(head + 38)), Scale(S16(head + 40)), Scale(S16(head + 42))];
        var hhea = tables["hhea"];
        Ascent = Scale(S16(hhea + 4));
        Descent = Scale(S16(hhea + 6));
        CapHeight = Scale(S16(tables["OS/2"] + 88));

        var measured = U16(hhea + 34);
        _widths = new int[U16(tables["maxp"] + 4)];
        for (var glyph = 0; glyph < _widths.Length; glyph++)
        {
            _widths[glyph] = Scale(U16(tables["hmtx"] + (Math.Min(glyph, measured - 1) * 4)));
        }

        ReadCharacters(tables["cmap"]);
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public bool IsBold { get; }

    /// <inheritdoc />
    public int Ascent { get; }

    /// <inheritdoc />
    public int Descent { get; }

    /// <inheritdoc />
    public int CapHeight { get; }

    /// <inheritdoc />
    public IReadOnlyList<int> Box { get; }

    /// <inheritdoc />
    public ReadOnlyMemory<byte> Program => _data;

    /// <inheritdoc />
    public ushort GlyphOf(int codePoint) => _glyphs.GetValueOrDefault(codePoint);

    /// <inheritdoc />
    public int WidthOf(ushort glyph) => _widths[glyph];

    /// <summary>
    /// Reads the table of characters.
    /// </summary>
    /// <param name="cmap">Where the table begins.</param>
    private void ReadCharacters(int cmap)
    {
        for (var i = 0; i < U16(cmap + 2); i++)
        {
            var table = cmap + (int)U32(cmap + 4 + (i * 8) + 4);
            if (U16(table) != 4)
            {
                continue;
            }

            var doubled = U16(table + 6);
            for (var segment = 0; segment < doubled; segment += 2)
            {
                var end = U16(table + 14 + segment);
                var start = U16(table + 16 + doubled + segment);
                var delta = U16(table + 16 + (2 * doubled) + segment);
                var offsetAt = table + 16 + (3 * doubled) + segment;
                var offset = U16(offsetAt);
                for (var character = (int)start; character <= end && character != 0xFFFF; character++)
                {
                    var glyph = offset == 0 ? character : U16(offsetAt + offset + ((character - start) * 2));
                    if (offset == 0 || glyph != 0)
                    {
                        _glyphs[character] = (ushort)((glyph + delta) & 0xFFFF);
                    }
                }
            }

            return;
        }

        throw new InvalidOperationException($"The font {Name} has no table of characters the cabinet reads.");
    }

    /// <summary>
    /// Turns the units of the font into thousandths.
    /// </summary>
    /// <param name="value">The measure in units.</param>
    /// <returns>The measure in thousandths.</returns>
    private int Scale(int value) => (int)Math.Round(value * 1000d / _units, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Reads two bytes as a number.
    /// </summary>
    /// <param name="at">Where they stand.</param>
    /// <returns>The number.</returns>
    private ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(at));

    /// <summary>
    /// Reads two bytes as a number with a sign.
    /// </summary>
    /// <param name="at">The place of the first one.</param>
    /// <returns>The signed number.</returns>
    private short S16(int at) => BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(at));

    /// <summary>
    /// Reads four bytes as a number.
    /// </summary>
    /// <param name="at">The place of the first of the four.</param>
    /// <returns>The large number.</returns>
    private uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(at));
}
