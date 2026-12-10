namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The incremental updates that follow a signed version, read byte by byte (review R3-T01): the part may hold nothing
/// but indirect objects (a stream's data skipped by its length, so nothing inside it is ever an object),
/// cross-reference sections, <c>startxref</c> and comments. Each revision is its objects, one section that lists
/// every one of them exactly where it stands and nothing else of its own, and <c>startxref</c> naming that section; the
/// first section's <c>/Prev</c> is the signed version's newest section and each next one's the one before. An entry
/// that points before the revision must repeat the current entry of that number (an object listed again unchanged),
/// never an older definition, and no object in use is freed. So every object a viewer can reach is one the check
/// sees, and every object the check sees is the one a viewer uses.
/// </summary>
internal sealed class PdfUpdate
{
    /// <summary>
    /// The newest definition of every number the update defines.
    /// </summary>
    private readonly Dictionary<int, PdfObject> _newest = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfUpdate"/> class.
    /// </summary>
    private PdfUpdate()
    {
    }

    /// <summary>
    /// Gets the revisions, oldest first.
    /// </summary>
    public List<Revision> Revisions { get; } = [];

    /// <summary>
    /// Gets every object the update defines, in the order of the file (a number may be defined again by a later
    /// revision).
    /// </summary>
    public IEnumerable<PdfObject> Objects => Revisions.SelectMany(static r => r.Objects);

    /// <summary>
    /// Reads the update that follows the signed version.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="from">Where the update starts (the length of the signed version).</param>
    /// <param name="end">Where the part read ends (the file's length, or the end of the bytes a signature covers).</param>
    /// <param name="before">The signed version.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The update.</returns>
    public static PdfUpdate Read(byte[] pdf, int from, int end, PdfFile before, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(budget);
        var update = new PdfUpdate();
        var state = new Dictionary<int, PdfXrefEntry>();
        var parser = new PdfParser(pdf, from, end, budget);
        var revision = new Revision { Start = from };
        while (!parser.AtEnd())
        {
            budget.Step();
            var at = parser.Position;
            if (parser.TryReadKeyword("xref"u8))
            {
                if (revision.Section is not null)
                {
                    throw PdfStructureException.Malformed("A revision of the update has two cross-reference sections.");
                }

                var table = PdfXrefSection.ReadTable(parser, at, budget, revision.Listed);
                if (table.Trailer["XRefStm"] is not null)
                {
                    throw PdfStructureException.Malformed("A revision of the update has two cross-reference sections.");
                }

                revision.Section = table;
                continue;
            }

            if (parser.TryReadKeyword("startxref"u8))
            {
                if (revision.Section is null || parser.ReadInteger() != revision.Section.Offset)
                {
                    throw PdfStructureException.Malformed("startxref does not name the revision's cross-reference.");
                }

                revision.End = parser.Position;
                update.Close(revision, before, state, budget);
                revision = new Revision { Start = parser.Position };
                continue;
            }

            var found = PdfObject.Read(parser, build: true, references: null, StreamLength);
            revision.Objects.Add(found);
            if (found.Type == "XRef")
            {
                if (!found.IsStream || revision.Section is not null)
                {
                    throw PdfStructureException.Malformed("A revision of the update has two cross-reference sections.");
                }

                var data = PdfStreams.Decode(pdf, found.DataStart, found.DataLength, found.Value, budget);
                revision.Section = PdfXrefSection.ReadStream(found.Offset, found.Number, found.Value, data, budget, revision.Listed);
            }
            else if (found.Type == "ObjStm")
            {
                var stream = PdfObjectStream.Open(pdf, found, budget);
                for (var index = 0; index < stream.Count; index++)
                {
                    revision.Objects.Add(stream.Read(index, build: true));
                }
            }
        }

        if (revision.Objects.Count > 0 || revision.Section is not null || update.Revisions.Count == 0)
        {
            throw PdfStructureException.Malformed("The update ends without a cross-reference and startxref.");
        }

        return update;
    }

    /// <summary>
    /// Gets the newest definition of a number in the update.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object, or <see langword="null"/> when the update does not define it.</returns>
    public PdfObject? Newest(int number) => _newest.GetValueOrDefault(number);

    /// <summary>
    /// The length of a stream of the update: written in its dictionary (an update has no reason to write it elsewhere,
    /// and its objects are read in order, before their cross-reference).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private static long StreamLength(PdfValue? value)
        => value is not null && value.TryInteger(out var length) ? length : throw PdfStructureException.Malformed("A stream of the update has no direct /Length.");

    /// <summary>
    /// Tells whether an entry names exactly this definition.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="defined">The definition.</param>
    /// <returns>Whether it does.</returns>
    private static bool Names(PdfXrefEntry entry, PdfObject defined) => defined.Container < 0
        ? entry.Type == 1 && entry.Value == defined.Offset && entry.Generation == defined.Generation
        : entry.Type == 2 && entry.Value == defined.Container && entry.Extra == defined.Index;

    /// <summary>
    /// Checks a finished revision against its cross-reference section and adds it.
    /// </summary>
    /// <param name="revision">The revision.</param>
    /// <param name="before">The signed version.</param>
    /// <param name="state">The entries the update's earlier revisions made current.</param>
    /// <param name="budget">The budget of the check.</param>
    private void Close(Revision revision, PdfFile before, Dictionary<int, PdfXrefEntry> state, PdfBudget budget)
    {
        var section = revision.Section!;
        var previous = Revisions.Count == 0 ? before.StartXref : Revisions[^1].Section!.Offset;
        if (section.Previous != previous)
        {
            throw PdfStructureException.Malformed("The update's /Prev does not name the cross-reference before it.");
        }

        var defined = new Dictionary<int, PdfObject>();
        foreach (var found in revision.Objects)
        {
            if (!defined.TryAdd(found.Number, found))
            {
                throw PdfStructureException.Malformed("A revision defines an object twice.");
            }

            // Every object stands in the section where it is (the cross-reference stream may leave itself out).
            var listed = revision.Entries.TryGetValue(found.Number, out var entry);
            if (listed ? !Names(entry, found) : found.Number != section.StreamNumber || found.Container >= 0)
            {
                throw PdfStructureException.Malformed("An object of the update is not where its cross-reference points.");
            }
        }

        foreach (var (number, entry) in revision.Entries)
        {
            if (defined.ContainsKey(number))
            {
                continue;
            }

            var current = state.TryGetValue(number, out var earlier) ? earlier : before.Entry(number);
            if (entry.InUse ? current != entry : number != 0 && current is not null)
            {
                // An entry of an object this revision does not define repeats its current place; nothing is freed.
                throw PdfStructureException.Malformed("The update's cross-reference points at another definition or frees an object.");
            }
        }

        foreach (var (number, entry) in revision.Entries)
        {
            if (entry.InUse)
            {
                state[number] = entry;
            }
        }

        // The update's entries a viewer may follow are at most a file's objects; the section's own are let go.
        if (state.Count > budget.Limits.MaxObjects)
        {
            throw PdfStructureException.Limit("The update has too many objects.");
        }

        revision.Entries.Clear();
        revision.Entries.TrimExcess();

        foreach (var found in revision.Objects)
        {
            _newest[found.Number] = found;
        }

        Revisions.Add(revision);
    }

    /// <summary>
    /// One revision of the update: its objects, its cross-reference section and where it lies.
    /// </summary>
    public sealed class Revision
    {
        /// <summary>Gets the first byte of the revision.</summary>
        public required int Start { get; init; }

        /// <summary>Gets or sets the byte after its <c>startxref</c>.</summary>
        public int End { get; set; }

        /// <summary>Gets the objects it defines, in the order of the file.</summary>
        public List<PdfObject> Objects { get; } = [];

        /// <summary>Gets or sets its cross-reference section.</summary>
        public PdfXrefSection? Section { get; set; }

        /// <summary>
        /// Gets the entries of its section by number while the revision is checked; emptied once it is (review R3-Q01:
        /// no revision keeps its section's entries).
        /// </summary>
        public Dictionary<int, PdfXrefEntry> Entries { get; } = [];

        /// <summary>
        /// Takes an entry of its section as the section is read (a number listed twice is refused by the section).
        /// </summary>
        /// <param name="number">The object number.</param>
        /// <param name="entry">The entry.</param>
        public void Listed(int number, PdfXrefEntry entry) => Entries[number] = entry;
    }
}
