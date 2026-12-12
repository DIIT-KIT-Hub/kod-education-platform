namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check has built of its file, by where it lies (review R3-V01): the objects written in the file and the
/// decoded object streams. A check reads its file several times — the signed version, then each part after it, each up
/// to another length — and every reading used to build the catalog, the pages and the form again; now each is built
/// once per check, so what a check builds follows its file, not the number of its parts. An object read up to one
/// length is the same object read up to another as long as it ends inside both: its last token (<c>endobj</c>) is
/// followed by a delimiter inside the first reading, or both readings end right after it. A stream whose
/// <c>/Length</c> names another object is never kept (another reading may find that object elsewhere), and whatever is
/// taken from here is checked again by the reading that takes it (its number and generation, and that it overlaps no
/// other object of that reading).
/// </summary>
internal sealed class PdfObjectCache
{
    /// <summary>
    /// The objects built, by the offset their entry names.
    /// </summary>
    private readonly Dictionary<int, Kept<PdfObject>> _objects = [];

    /// <summary>
    /// The object streams decoded, by the offset of their container's entry.
    /// </summary>
    private readonly Dictionary<int, Kept<(PdfObject Container, PdfObjectStream Stream)>> _streams = [];

    /// <summary>
    /// The file they were read from (a budget serves one check of one file; another file empties the cache).
    /// </summary>
    private byte[]? _file;

    /// <summary>
    /// The file whose first object <see cref="_first"/> is.
    /// </summary>
    private byte[]? _firstOf;

    /// <summary>
    /// The value of the first object of <see cref="_firstOf"/>, or the null object when the file begins with none.
    /// </summary>
    private PdfValue _first = PdfValue.Null;

    /// <summary>
    /// Gets the value of the file's first object (whether viewers take the file as linearized: review R3-W03), read once
    /// per check however many parts of the check read the file to its end.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="read">Reads it.</param>
    /// <returns>The value, or the null object when the file begins with no object.</returns>
    public PdfValue FirstObject(byte[] file, Func<PdfValue> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (!ReferenceEquals(file, _firstOf))
        {
            _first = read();
            _firstOf = file;
        }

        return _first;
    }

    /// <summary>
    /// Finds an object built from the file at an offset by an earlier reading, if it is the object a reading up to
    /// <paramref name="length"/> would build there.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The offset the entry names.</param>
    /// <param name="length">The length of the reading.</param>
    /// <returns>The object, or <see langword="null"/>.</returns>
    public PdfObject? Find(byte[] file, int offset, int length)
        => ReferenceEquals(file, _file) && _objects.TryGetValue(offset, out var kept) && kept.FitsIn(length) ? kept.Value : null;

    /// <summary>
    /// Keeps an object built from the file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The offset its entry names.</param>
    /// <param name="length">The length of the reading that built it.</param>
    /// <param name="found">The object.</param>
    public void Keep(byte[] file, int offset, int length, PdfObject found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (!found.IsStream || found.Value["Length"] is not { IsReference: true })
        {
            Hold(file);
            _objects[offset] = new(found, found.End, length);
        }
    }

    /// <summary>
    /// Finds an object stream decoded by an earlier reading, if it is the one a reading up to <paramref name="length"/>
    /// would decode there.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The offset its container's entry names.</param>
    /// <param name="length">The length of the reading.</param>
    /// <returns>The container and the object stream, or <see langword="null"/>.</returns>
    public (PdfObject Container, PdfObjectStream Stream)? FindStream(byte[] file, int offset, int length)
        => ReferenceEquals(file, _file) && _streams.TryGetValue(offset, out var kept) && kept.FitsIn(length) ? kept.Value : null;

    /// <summary>
    /// Keeps a decoded object stream.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The offset its container's entry names.</param>
    /// <param name="length">The length of the reading that decoded it.</param>
    /// <param name="container">The container, read with its data.</param>
    /// <param name="stream">The object stream.</param>
    public void KeepStream(byte[] file, int offset, int length, PdfObject container, PdfObjectStream stream)
    {
        ArgumentNullException.ThrowIfNull(container);
        if (container.Value["Length"] is not { IsReference: true })
        {
            Hold(file);
            _streams[offset] = new((container, stream), container.End, length);
        }
    }

    /// <summary>
    /// Makes the cache the one of a file, emptying it when it held another's.
    /// </summary>
    /// <param name="file">The file.</param>
    private void Hold(byte[] file)
    {
        if (!ReferenceEquals(file, _file))
        {
            _objects.Clear();
            _streams.Clear();
            _file = file;
        }
    }

    /// <summary>
    /// Something read from the file: where it ends and the length of the reading that read it.
    /// </summary>
    /// <typeparam name="T">The kind of what was read.</typeparam>
    /// <param name="Value">The object or object stream.</param>
    /// <param name="End">The byte after its last token.</param>
    /// <param name="Length">The length of the reading.</param>
    private readonly record struct Kept<T>(T Value, int End, int Length)
    {
        /// <summary>
        /// Tells whether a reading up to a length reads the same: it ends inside that reading, and either a delimiter
        /// followed it inside the first one or both readings end right after it.
        /// </summary>
        /// <param name="length">The length of the reading.</param>
        /// <returns>Whether it does.</returns>
        public bool FitsIn(int length) => End <= length && (End < Length || length == Length);
    }
}
