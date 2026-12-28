namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The incremental updates that follow a signed version, read byte by byte (review R3-T01): the part may hold nothing
/// but indirect objects (a stream's data skipped by its length, so nothing inside it is ever an object),
/// cross-reference sections, <c>startxref</c> and comments. Each revision is its objects, one section that lists
/// every one of them exactly where it stands and nothing else of its own, and <c>startxref</c> naming that section; the
/// first section's <c>/Prev</c> is the signed version's newest section and each next one's the one before. An entry
/// that points before the revision must repeat the current entry of that number (an object listed again unchanged),
/// never an older definition, and no object in use is freed (whatever the free entry's generation: PDFium skips a
/// classic table's free row, review R3-X01) or defined again under another generation — nor one the
/// signed version freed under another generation than its last definition's (review R6-Y02: pdf.js, finding an object
/// of another generation than the reference it follows, rebuilds the cross-reference from the text of the file and
/// reads other objects than the check). So every object a viewer can reach is
/// one the check sees, and every object the check sees is the one a viewer uses. A number the signed version's own
/// sections freed keeps its last definition (<see cref="PdfFile.LastDefinition"/>): the update may define it again,
/// and that is a change of the object PDFium still shows, never a new object (<see cref="PdfIncrement"/>); an entry
/// pointing back at that old definition is refused like any entry to an older definition.
/// <para>
/// The revisions are those a viewer reaches from the <c>startxref</c> it takes (review R6-V01): viewers search the file
/// backwards for the last <c>startxref</c>, wherever it stands, and follow it and the <c>/Prev</c> chain. So no comment
/// of the update may hold <c>startxref</c>, only white space may stand between the keyword and its offset, the last
/// <c>startxref</c> of the bytes read must be the one that closes the last revision, and the last <c>%%EOF</c> of a
/// file read to its end must come after it (a reader that looks back from the last <c>%%EOF</c> finds that keyword
/// too). A revision hidden in a stream's data and named by a <c>startxref</c> in a comment reaches no viewer then: such
/// a file is refused.
/// </para>
/// <para>
/// Viewers do not all look for that keyword the same way (review R3-W03): PDFium searches only the last kilobytes of
/// the file and rebuilds the cross-reference from the objects when it finds none there, and pdf.js takes the
/// cross-reference after the first object of a file whose linearization dictionary is current. So a file read to its
/// end must end the way every viewer finds its last revision: its last <c>startxref</c> within the last
/// <see cref="TailLength"/> bytes, followed by nothing but its offset, <c>%%EOF</c> and white space; and the first
/// object of the file may not be a linearization dictionary whose <c>/L</c> is the file's length. A document saved for
/// fast web view can still be signed: every update after it leaves its <c>/L</c> shorter than the file, so every viewer
/// knows the linearization is stale and reads the file from its end, as the check does.
/// </para>
/// <para>
/// The update may hold none of the structures known to send a viewer to rebuild the cross-reference from the text of the
/// file (review R6-Z01): a reference to an object in use names its generation, an object stream has generation 0 and its
/// number is not used again, and the number of an object stream is neither the offset of an object of the update nor the
/// next free object of a free entry (pdf.js compares these numbers alone; review R6-A01). And whatever else might make a
/// viewer rebuild it, the update's bytes hold nothing a rebuilding would find beside the objects checked here
/// (<see cref="CheckNothingHidden"/>).
/// </para>
/// <para>
/// The update may have at most <see cref="PdfLimits.MaxRevisions"/> revisions (review R3-W02), and the entries it keeps
/// count against the memory of the check (review R3-W04).
/// </para>
/// </summary>
internal sealed class PdfUpdate
{
    /// <summary>
    /// How many bytes at the end of a file the last <c>startxref</c> must stand in (review R3-W03: PDFium searches the
    /// last 4096, every other viewer at least that many; the keyword, an offset of at most ten digits and
    /// <c>%%EOF</c> take a few dozen).
    /// </summary>
    public const int TailLength = 1024;

    /// <summary>
    /// The newest definition of every number the update defines.
    /// </summary>
    private readonly Dictionary<int, PdfObject> _newest = [];

    /// <summary>
    /// The numbers of the object streams of the revisions read so far.
    /// </summary>
    private readonly HashSet<int> _containers = [];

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
        var parser = new PdfParser(pdf, from, end, budget) { RefusesStartxrefInComments = true };
        var revision = new Revision { Start = from };
        var lastStartxref = -1;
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

                // A row "in use at offset 0" is not taken for a reserved number here, unlike in the version that is
                // signed (review R6-D02): no writer of an update reserves numbers, and over a number the signed version
                // freed such a row would end the object PDFium still shows. It stays an entry that names no object.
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
                // A viewer reads the offset right after the keyword: nothing but white space may stand between them.
                var offset = parser.Position;
                while (offset < end && PdfParser.IsWhite(pdf[offset]))
                {
                    offset++;
                }

                if (revision.Section is null || (offset < end && pdf[offset] == '%') || parser.ReadInteger() != revision.Section.Offset)
                {
                    throw PdfStructureException.Malformed("startxref does not name the revision's cross-reference.");
                }

                if (update.Revisions.Count >= budget.Limits.MaxRevisions)
                {
                    throw PdfStructureException.Limit("The update has too many revisions.");
                }

                lastStartxref = at;
                revision.Startxref = at;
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

        CheckViewersStartxref(pdf, from, end, lastStartxref, budget);
        CheckNothingHidden(pdf, from, end, update.Revisions, budget);
        return update;
    }

    /// <summary>
    /// Gets the newest definition of a number in the update.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object, or <see langword="null"/> when the update does not define it.</returns>
    public PdfObject? Newest(int number) => _newest.GetValueOrDefault(number);

    /// <summary>
    /// Gets the part of the update before one of its revisions, as a reading that ended where that revision starts
    /// reads it (its revisions were read and checked the same way), so the part is not read again.
    /// </summary>
    /// <param name="revision">The revision.</param>
    /// <returns>The revisions before it.</returns>
    public PdfUpdate Before(Revision revision)
    {
        var part = new PdfUpdate();
        foreach (var earlier in Revisions.TakeWhile(r => r != revision))
        {
            part.Revisions.Add(earlier);
            foreach (var found in earlier.Objects)
            {
                part._newest[found.Number] = found;
            }
        }

        return part;
    }

    /// <summary>
    /// The length of a stream of the update: written in its dictionary (an update has no reason to write it elsewhere,
    /// and its objects are read in order, before their cross-reference).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private static long StreamLength(PdfValue? value)
        => value is not null && value.TryInteger(out var length) ? length : throw PdfStructureException.Malformed("A stream of the update has no direct /Length.");

    /// <summary>
    /// Checks that a viewer takes the <c>startxref</c> that closes the last revision (review R6-V01): the last
    /// occurrence of the keyword in the bytes read, wherever it stands (a comment, a string, a stream's data), is that
    /// one; and a file read to its end ends as every viewer finds it (<see cref="CheckFileEnd"/>).
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="from">Where the update starts.</param>
    /// <param name="end">Where the part read ends.</param>
    /// <param name="lastStartxref">Where the keyword that closes the last revision stands.</param>
    /// <param name="budget">The budget of the check.</param>
    private static void CheckViewersStartxref(byte[] pdf, int from, int end, int lastStartxref, PdfBudget budget)
    {
        var part = pdf.AsSpan(from, end - from);
        var keyword = part.LastIndexOf("startxref"u8);
        budget.Bytes(part.Length - Math.Max(keyword, 0));
        if (from + keyword != lastStartxref)
        {
            throw PdfStructureException.Malformed("A viewer would take another startxref than the one of the last revision.");
        }

        if (end == pdf.Length)
        {
            CheckFileEnd(pdf, lastStartxref, budget);
            CheckLinearization(pdf, budget);
        }
    }

    /// <summary>
    /// Checks the end of a file read to its end (review R3-W03): its last <c>startxref</c> stands within the last
    /// <see cref="TailLength"/> bytes, and after it come only white space, its offset, white space, <c>%%EOF</c> and white
    /// space — so the last <c>%%EOF</c> follows it and no viewer, however far back it looks, finds another revision.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="lastStartxref">Where the keyword that closes the last revision stands.</param>
    /// <param name="budget">The budget of the check.</param>
    private static void CheckFileEnd(byte[] pdf, int lastStartxref, PdfBudget budget)
    {
        if (pdf.Length - lastStartxref > TailLength)
        {
            throw PdfStructureException.Malformed("The last startxref is too far from the end of the file.");
        }

        budget.Bytes(pdf.Length - lastStartxref);
        var at = lastStartxref + "startxref".Length;
        at = SkipWhite(pdf, at);
        var digits = at;
        while (at < pdf.Length && char.IsAsciiDigit((char)pdf[at]))
        {
            at++;
        }

        at = SkipWhite(pdf, at);
        if (at == digits || !pdf.AsSpan(at).StartsWith("%%EOF"u8) || SkipWhite(pdf, at + "%%EOF".Length) != pdf.Length)
        {
            throw PdfStructureException.Malformed("The file does not end with startxref, its offset and %%EOF.");
        }
    }

    /// <summary>
    /// Refuses a file whose first object is a linearization dictionary (ISO 32000-2 Annex F) whose <c>/L</c> is the
    /// file's length (review R3-W03): a viewer that trusts it reads the cross-reference after that object instead of the
    /// one the last <c>startxref</c> names. An update always makes a true <c>/L</c> shorter than the file, so only a
    /// dictionary written to match the whole file with its updates is refused.
    /// <para>
    /// Viewers read numbers whatever their form (review R3-X02): pdf.js takes <c>1. 0 obj</c> or <c>1.0 0 obj</c> for
    /// an object header and <c>12345.0</c> or <c>+12345</c> for the integer it equals, PDFium cuts a real <c>/L</c> to its
    /// integer part where pdf.js finds the file not linearized. So the first object is read under a header of two
    /// numbers in any form, and its <c>/L</c> must be a direct number: a reference or any other value is refused, a real
    /// that is no whole number (<c>12345.5</c>) is refused as read two ways, and a whole number equal to the file's
    /// length, in any form, is refused as before. A dictionary without <c>/L</c> is no linearization for any viewer, and
    /// a stale <c>/L</c>, shorter than the file, stays ignored.
    /// </para>
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="budget">The budget of the check.</param>
    private static void CheckLinearization(byte[] pdf, PdfBudget budget)
    {
        var first = budget.Objects.FirstObject(pdf, () =>
        {
            var parser = new PdfParser(pdf, 0, pdf.Length, budget);
            parser.SkipBlank();
            return parser.TryReadAnyObjectHeader() ? parser.ReadValue(build: true) : PdfValue.Null;
        });
        if (!first.IsDictionary || first["Linearized"] is null || first["L"] is not { } length)
        {
            return;
        }

        if (length.Kind != PdfValueKind.Number)
        {
            throw PdfStructureException.Malformed("The file's linearization dictionary has an /L that is no number.");
        }

        if (length.Number != decimal.Truncate(length.Number))
        {
            throw PdfStructureException.Malformed("The file's linearization dictionary has an /L that is no whole number: viewers read it differently.");
        }

        if (length.Number == pdf.Length)
        {
            throw PdfStructureException.Malformed("The file's linearization dictionary names its whole length: a viewer would read another cross-reference.");
        }
    }

    /// <summary>
    /// Refuses an update whose bytes hold what a viewer that rebuilds the cross-reference from the text of the file would
    /// take for an object or a trailer beside the ones read here (reviews R6-A01, R6-A02): a defence in depth for the
    /// whole class. Every such attack hid <c>4 0 obj</c> in a stream of the update (the bytes of a certificate) and found
    /// one more structure that makes pdf.js rebuild. So wherever it stands — in a stream's data as they stand in the file,
    /// a string, a name, a comment — the update holds none of these but where its own objects and sections stand
    /// (<see cref="StructureOf"/>):
    /// <list type="bullet">
    /// <item><c>endobj</c> and <c>12 0 obj</c> as words, alternatives of the expression pdf.js 6.5 looks for while it
    /// rebuilds, <c>\b(endobj|\d+\s+\d+\s+obj|xref|trailer\s*&lt;&lt;)\b</c>;</item>
    /// <item><c>trailer</c> before white space or <c>&lt;&lt;</c>, and any <c>trailer</c> after an <c>xref</c>. What follows
    /// the white space does not matter: pdf.js takes the word at the beginning of a line for a trailer and only then reads
    /// a dictionary after it, by its own idea of white space and comments (review R3-B01: a NUL before the <c>&lt;&lt;</c>
    /// passed). An <c>xref</c> alone is let through: it only makes pdf.js look for the next <c>trailer</c>, which is the update's own, and four bytes do
    /// occur by chance — once in some four billion bytes of random data, so in one of a few thousand large revocation
    /// lists, which every later signature would meet;</item>
    /// <item><c>/XRef</c> in an object that is no cross-reference stream of the update.</item>
    /// </list>
    /// White space is every byte either pdf.js's expressions or the PDF syntax take for it (<see cref="IsSpace"/>).
    /// In compressed or DER data <c>12 0 obj</c>, the likeliest of these, occurs by chance about five times in 10^14 bytes.
    /// The time is linear in the update: no byte is looked at more than a few times.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="from">Where the update starts.</param>
    /// <param name="end">Where the part read ends.</param>
    /// <param name="revisions">The revisions read.</param>
    /// <param name="budget">The budget of the check.</param>
    private static void CheckNothingHidden(byte[] pdf, int from, int end, List<Revision> revisions, PdfBudget budget)
    {
        var own = StructureOf(pdf, revisions, budget);
        var part = pdf.AsSpan(0, end);
        var table = false;
        for (var at = from; at < end; at++)
        {
            if ((at & 0xffff) == 0)
            {
                budget.Bytes(0x10000);
            }

            var hidden = false;
            if (part[at] == 'o' && part[at..].StartsWith("obj"u8) && !IsWord(pdf, at + 3))
            {
                var closes = at - 3 >= from && part[(at - 3)..].StartsWith("endobj"u8) && !IsWord(pdf, at - 4);
                var start = closes ? at - 3 : HeaderBefore(pdf, at);
                hidden = start >= 0 && !own.Contains(start);
            }
            else if (part[at] == 'x' && part[at..].StartsWith("xref"u8))
            {
                table |= !own.Contains(at);
            }
            else if (part[at] == 't' && part[at..].StartsWith("trailer"u8) && !own.Contains(at))
            {
                var next = at + "trailer".Length;
                hidden = table || (next < end && (IsSpace(pdf, next) || part[next..].StartsWith("<<"u8)));
            }

            if (hidden)
            {
                throw PdfStructureException.Malformed("The update hides what a viewer searching the text of the file takes for an object or a trailer.");
            }
        }
    }

    /// <summary>
    /// Where the objects and sections of an update stand: the offsets of their headers, of <c>endobj</c>, <c>xref</c> (also
    /// the one in <c>startxref</c>) and <c>trailer</c>. An object that holds <c>/XRef</c> as pdf.js looks for it
    /// (<c>/XRefStm</c> is another name) without being the cross-reference stream of its revision is refused: a rebuilding
    /// would read it as one.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="revisions">The revisions of the update.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The offsets.</returns>
    private static HashSet<int> StructureOf(byte[] pdf, List<Revision> revisions, PdfBudget budget)
    {
        var own = new HashSet<int>();
        foreach (var revision in revisions)
        {
            var section = revision.Section!;
            own.Add(revision.Startxref + "start".Length);
            if (section.StreamNumber < 0)
            {
                own.Add(section.Offset);
                own.Add(section.TrailerOffset);
            }

            foreach (var found in revision.Objects)
            {
                budget.Step();
                if (found.Container >= 0)
                {
                    continue;
                }

                own.Add(found.Offset);
                own.Add(found.End - "endobj".Length);
                if (found.Number == section.StreamNumber)
                {
                    continue;
                }

                budget.Bytes(found.End - found.Offset);
                var rest = pdf.AsSpan(found.Offset, found.End - found.Offset);
                for (var at = rest.IndexOf("/XRef"u8); at >= 0; at = rest.IndexOf("/XRef"u8))
                {
                    rest = rest[(at + "/XRef".Length)..];
                    if (!rest.IsEmpty && rest[0] < 0x40)
                    {
                        throw PdfStructureException.Malformed("An object of the update holds /XRef: a viewer may read it as a cross-reference.");
                    }
                }
            }
        }

        return own;
    }

    /// <summary>
    /// Where the header <c>12 0 obj</c> whose keyword stands at a position begins, as the expression
    /// <c>\b\d+\s+\d+\s+obj</c> finds it, a NUL being white space too (<see cref="IsSpace"/>). The bytes gone over hold no keyword, so looking back from every one of them
    /// takes time linear in the file.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="keyword">Where <c>obj</c> stands.</param>
    /// <returns>The offset of its first digit, or -1 when the keyword ends no such header.</returns>
    private static int HeaderBefore(byte[] pdf, int keyword)
    {
        var at = keyword;
        for (var part = 0; part < 4; part++)
        {
            var from = at;
            while (part % 2 == 0 ? IsSpace(pdf, at - 1) : at > 0 && char.IsAsciiDigit((char)pdf[at - 1]))
            {
                at--;
            }

            if (at == from)
            {
                return -1;
            }
        }

        return IsWord(pdf, at - 1) ? -1 : at;
    }

    /// <summary>
    /// Tells whether a byte of the file is a word character of a regular expression: a letter, a digit or <c>_</c>.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="at">The position, perhaps outside the file.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsWord(byte[] pdf, int at)
        => at >= 0 && at < pdf.Length && (char.IsAsciiLetterOrDigit((char)pdf[at]) || pdf[at] == '_');

    /// <summary>
    /// Tells whether a byte of the file is white space for anything that searches its text: tab to carriage return, space
    /// and no-break space, as a regular expression has it, and NUL, which the PDF syntax counts as white space (ISO
    /// 32000-2 §7.2.3) and a regular expression does not (review R3-B01).
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="at">The position, perhaps outside the file.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsSpace(byte[] pdf, int at)
        => at >= 0 && at < pdf.Length && pdf[at] is 0 or (>= 9 and <= 13) or 0x20 or 0xa0;

    /// <summary>
    /// Moves past white space.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="at">Where to start.</param>
    /// <returns>The first byte that is no white space, or the file's length.</returns>
    private static int SkipWhite(byte[] pdf, int at)
    {
        while (at < pdf.Length && PdfParser.IsWhite(pdf[at]))
        {
            at++;
        }

        return at;
    }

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
    /// Checks the generations of every reference of a revision (<see cref="PdfFile.CheckGeneration"/>) and that no object
    /// of it stands at an offset that is the number of an object stream (review R6-Z01).
    /// </summary>
    /// <param name="revision">The revision.</param>
    /// <param name="before">The signed version.</param>
    /// <param name="state">The entries of the update up to this revision.</param>
    /// <param name="budget">The budget of the check.</param>
    private void CheckReferences(Revision revision, PdfFile before, Dictionary<int, PdfXrefEntry> state, PdfBudget budget)
    {
        PdfXrefEntry? Current(int number) => state.TryGetValue(number, out var entry) ? entry : before.Entry(number);
        foreach (var value in revision.Objects.Select(static o => o.Value).Append(revision.Section!.Trailer))
        {
            foreach (var reference in PdfFile.References(value))
            {
                budget.Step();
                PdfFile.CheckGeneration(reference.Generation, Current(reference.ObjectNumber));
            }
        }

        // An object stream among the objects an offset may name: one of the update up to this revision (of the signed
        // version, one its entries name as a container).
        foreach (var found in revision.Objects)
        {
            budget.Step();
            if (found.Container < 0 && (_containers.Contains(found.Offset) || before.IsContainer(found.Offset)))
            {
                throw PdfStructureException.Malformed("An object of the update stands at the number of an object stream.");
            }
        }
    }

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
        budget.EntriesKept(revision.Entries.Count);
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

            if (_containers.Contains(found.Number))
            {
                throw PdfStructureException.Malformed("The update uses the number of one of its object streams again.");
            }

            // Every object stands in the section where it is (the cross-reference stream may leave itself out).
            var listed = revision.Entries.TryGetValue(found.Number, out var entry);
            if (listed ? !Names(entry, found) : found.Number != section.StreamNumber || found.Container >= 0)
            {
                throw PdfStructureException.Malformed("An object of the update is not where its cross-reference points.");
            }

            // An object in use is defined again under its generation (review R3-X01): the references to it name that
            // generation, and a reader that checks it and one that does not would take different objects. A number the
            // signed version freed keeps the generation of its last definition (review R6-Y02): the update changes the
            // object a viewer that skips the free row still reads, and the references to it name that generation.
            var current = state.TryGetValue(found.Number, out var earlier) ? earlier : before.LastEntryInUse(found.Number);
            if (current is { } now && now.Generation != found.Generation)
            {
                throw PdfStructureException.Malformed("An object of the update is defined again with another generation.");
            }
        }

        foreach (var (number, entry) in revision.Entries)
        {
            if (defined.ContainsKey(number))
            {
                continue;
            }

            if (entry is { InUse: false, Value: > 0 } && (_containers.Contains(entry.Value) || before.IsContainer(entry.Value)))
            {
                // pdf.js may take an object that stream holds for the number, though its entry is free (review R6-A01).
                throw PdfStructureException.Malformed("A free entry of the update names an object stream as the next free object.");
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
            if (entry.InUse && state.TryAdd(number, entry))
            {
                budget.EntriesKept(1);
            }
            else if (entry.InUse)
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
        _containers.UnionWith(revision.Objects.Where(static o => o.Container >= 0).Select(static o => o.Container));
        CheckReferences(revision, before, state, budget);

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

        /// <summary>Gets or sets where its keyword <c>startxref</c> stands.</summary>
        public int Startxref { get; set; } = -1;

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
