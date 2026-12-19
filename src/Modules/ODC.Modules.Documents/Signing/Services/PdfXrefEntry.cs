namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// One entry of a cross-reference section (ISO 32000-2 §7.5.4, §7.5.8.3): free, an object at an offset of the file, or
/// an object inside an object stream. Three integers (12 bytes): a file's cross-reference costs memory per distinct
/// number only, and little of it (review R3-Q01).
/// </summary>
/// <param name="Type">0 free, 1 in the file, 2 in an object stream.</param>
/// <param name="Value">The offset (type 1; a file read is never longer than <see cref="int.MaxValue"/>), the object stream's
/// number (type 2), or what stands in that place of a free entry, the number of the next free object: pdf.js compares it
/// with an object stream's number too (review R6-A01, <see cref="PdfFile"/>).</param>
/// <param name="Extra">The generation (types 0 and 1) or the index inside the object stream (type 2).</param>
internal readonly record struct PdfXrefEntry(int Type, int Value, int Extra)
{
    /// <summary>Gets a value indicating whether the entry is in use.</summary>
    public bool InUse => Type != 0;

    /// <summary>Gets the generation of the object (0 inside an object stream).</summary>
    public int Generation => Type == 2 ? 0 : Extra;

    /// <summary>
    /// A free entry.
    /// </summary>
    /// <param name="next">The number of the next free object.</param>
    /// <param name="generation">The next generation.</param>
    /// <returns>The entry.</returns>
    public static PdfXrefEntry Free(int next, int generation) => new(0, next, generation);

    /// <summary>
    /// An object at an offset of the file.
    /// </summary>
    /// <param name="offset">The offset of its header.</param>
    /// <param name="generation">Its generation.</param>
    /// <returns>The entry.</returns>
    public static PdfXrefEntry InFile(int offset, int generation) => new(1, offset, generation);

    /// <summary>
    /// An object inside an object stream.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <param name="index">The object's index inside it.</param>
    /// <returns>The entry.</returns>
    public static PdfXrefEntry Compressed(int container, int index) => new(2, container, index);
}
