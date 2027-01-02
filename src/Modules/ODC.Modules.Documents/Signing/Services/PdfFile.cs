namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A PDF up to a length (the signed version a signature follows) as a viewer reads it: through its cross-reference
/// sections, from the last <c>startxref</c> along <c>/Prev</c>, the newest entry of a number winning — never by
/// searching the text, so a definition hidden in another stream's data or a second definition the cross-reference does
/// not list counts for nothing (review R3-T01). Objects are read when asked for; <see cref="IsReferenced"/> reads every
/// object in use once (each must stand where its entry says) for the numbers they refer to. No object may overlap
/// another: an entry that points inside an object another entry names (into one of its literal strings, say) is
/// refused, so nested objects cannot make the reading build the same bytes again and again (review R3-V01), and what a
/// reading builds is kept for the whole check (<see cref="PdfBudget.Objects"/>).
/// <para>
/// A stream whose <c>/Length</c> is a reference takes its length from an integer object, never from a stream (ISO
/// 32000-2 §7.3.8.2: the length object is an integer), so resolving a length never resolves another one in the file,
/// and the numbers being resolved are tracked and their chain bounded (review R3-W01: a <c>/Length</c> that named its
/// own stream, or a cycle of streams naming each other's lengths, recursed until the stack overflowed and the process
/// ended). The file's offsets count from its first byte, where its header <c>%PDF-</c> must stand (review R3-W03: a
/// viewer that finds the header further on counts every offset from there and reads other objects).
/// </para>
/// <para>
/// Every number remembers its last definition in use (review R3-X01, <see cref="EverUsed"/>, <see cref="LastDefinition"/>):
/// a newer section may free a number an older one used — incremental saves free deleted objects so —, and viewers do
/// not agree on it: PDFium skips a classic table's free row whatever its generation, so for it the object stays alive
/// (review R6-Z05), while a free entry of a cross-reference stream frees it there too, and pdf.js takes the number as free
/// in every case. The reading keeps the object alive in all of them — its last definition is read for the references of
/// the file (<see cref="IsReferenced"/>) and laid beside the other objects —, so it sees at least what any viewer sees. An update that defines such a number again therefore changes that object, never adds a new one
/// (<see cref="PdfIncrement"/> compares it with its last definition). A hybrid file's table and its <c>/XRefStm</c> are
/// one revision: a number free in the table and in use in the stream is in use (the stream decides, as ISO 32000-2
/// §7.5.8.4 and PDFium read it), while one in use in the table and free in the stream,
/// or in use in both at different places, is read differently by different viewers and refused. pdf.js keeps the first
/// entry it reads, the table's, so for it a number the table frees stays free: the file is refused when anything refers
/// to such a number (review R6-A02, <see cref="CheckFreedByTable"/>). What Word writes is not such a file: its newest
/// section is an empty table whose stream comes before the older table with the free rows, for pdf.js too.
/// </para>
/// <para>
/// Three forms common writers produce are read as every viewer reads them (review R6-D02; the reader refused them, and
/// with them most files of Acrobat, macOS, iOS and Google Docs). A table's row <c>0000000000 00000 n</c> is a number
/// reserved and never written, so it is a free entry here (<see cref="PdfXrefSection.ReadTable"/>): free for
/// <see cref="Entry"/> and <see cref="InUse"/>, and under it an older definition is kept like under any free row
/// (<see cref="EverUsed"/>, <see cref="LastDefinition"/>: PDFium keeps an older definition of a higher generation or
/// in an object stream), so an update that defines the number changes that object or adds a new one by the usual rules.
/// Not the number of the file's first object, which poppler would read for it (<see cref="IsReserved"/>), and not in a
/// hybrid file's table, where pdf.js and PDFium keep the row over the stream's entry. The free row of object 0 may
/// carry generation 65536 (MuPDF). And an object stream's <c>/Extends</c> is not followed, as no viewer follows it
/// (<see cref="PdfObjectStream"/>): an object stands in an object stream only where an entry names it.
/// </para>
/// <para>
/// The structures known to send pdf.js to rebuild the cross-reference from the text of the file are refused too (reviews
/// R6-Z01, R6-A01, R6-A02, found in the source of pdf.js 6.5): the rebuilt file may show an object no entry names, which
/// refers to a number an update adds later, unseen by the check. Besides what the sections and streams refuse: a
/// reference of an object in use or of a trailer to an object in use under another generation (a <c>/Length</c>'s too);
/// a hybrid file's <c>/XRefStm</c> with a <c>/Prev</c> of its own (pdf.js follows it, others do not); an object stream
/// with a slot that is not exactly one value, whether or not an entry names the slot; one holding a number that its
/// entry places elsewhere in a way pdf.js, which compares an entry's offset alone, takes for that stream; a catalog or a
/// root of the page tree that is no dictionary; and, after one of these two, an object stream or a section, a token
/// pdf.js cannot read (it reads ahead). Nothing proves this list complete, so an update is refused as well when its own
/// bytes hold what such a rebuilding would take for an object or a trailer (<see cref="PdfUpdate"/>).
/// </para>
/// </summary>
internal sealed class PdfFile
{
    /// <summary>
    /// How many <c>/Length</c> objects one length may go through: a stream's length object inside an object stream, and
    /// that object stream's own length object in the file (review R3-W01).
    /// </summary>
    private const int MaxLengthChain = 2;

    /// <summary>
    /// The whole file.
    /// </summary>
    private readonly byte[] _pdf;

    /// <summary>
    /// The budget of the check.
    /// </summary>
    private readonly PdfBudget _budget;

    /// <summary>
    /// The current entry of every number, with the revision that gave it.
    /// </summary>
    private readonly Dictionary<int, Kept> _entries = [];

    /// <summary>
    /// The last definitions in use of numbers a newer section frees, read so far (apart from the current objects, so
    /// a reference to a freed number still resolves to nothing).
    /// </summary>
    private readonly Dictionary<int, PdfObject> _formerObjects = [];

    /// <summary>
    /// The objects read so far.
    /// </summary>
    private readonly Dictionary<int, PdfObject> _objects = [];

    /// <summary>
    /// The object streams decoded for the objects read so far.
    /// </summary>
    private readonly Dictionary<int, PdfObjectStream> _streams = [];

    /// <summary>
    /// The trailers of the sections, newest first.
    /// </summary>
    private readonly List<PdfValue> _trailers = [];

    /// <summary>
    /// The numbers a hybrid file's table frees while its <c>/XRefStm</c> places them (review R6-A02): in use for this
    /// reader and for PDFium, free for pdf.js.
    /// </summary>
    private readonly HashSet<int> _freedByTable = [];

    /// <summary>
    /// The numbers of the <c>/Length</c> objects being resolved (review R3-W01).
    /// </summary>
    private readonly HashSet<int> _resolvingLengths = [];

    /// <summary>
    /// How often the objects in use refer to each number, once read.
    /// </summary>
    private Dictionary<int, int>? _references;

    /// <summary>
    /// The numbers the trailers refer to, once read.
    /// </summary>
    private HashSet<int>? _trailerReferences;

    /// <summary>
    /// The offsets the entries of objects in the file name, in ascending order, once an object is read.
    /// </summary>
    private int[]? _offsets;

    /// <summary>
    /// The numbers of the object streams the entries name, once asked for.
    /// </summary>
    private HashSet<int>? _containers;

    /// <summary>
    /// The revision whose sections are being merged: 0 for the newest, one more for each <c>/Prev</c> (a hybrid file's
    /// table and its <c>/XRefStm</c> are one revision).
    /// </summary>
    private int _revision;

    /// <summary>
    /// Whether the entries being merged are a hybrid file's <c>/XRefStm</c>, after its table.
    /// </summary>
    private bool _mergingStream;

    /// <summary>
    /// What decrypts the streams of an encrypted file that was opened (<see cref="Unlock"/>).
    /// </summary>
    private PdfCipher? _cipher;

    /// <summary>
    /// The number the file's first object is written under, once asked for; -1 when the file begins with no integer.
    /// </summary>
    private int? _firstNumber;

    /// <summary>
    /// Initializes a new instance of the <see cref="PdfFile"/> class.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="length">The length of the part read.</param>
    /// <param name="budget">The budget of the check.</param>
    private PdfFile(byte[] pdf, int length, PdfBudget budget)
    {
        _pdf = pdf;
        Length = length;
        _budget = budget;
    }

    /// <summary>
    /// Gets the length of the part read.
    /// </summary>
    public int Length { get; }

    /// <summary>
    /// Gets the offset the last <c>startxref</c> names: the newest cross-reference section.
    /// </summary>
    public long StartXref { get; private init; }

    /// <summary>
    /// Gets the newest trailer.
    /// </summary>
    public PdfValue Trailer => _trailers[0];

    /// <summary>
    /// Gets the highest object number ever in use, or -1 when none is (review R3-X04: an update's <c>/Size</c> must
    /// exceed it; a number a newer section frees counts, since PDFium keeps its object).
    /// </summary>
    public int HighestInUse { get; private set; } = -1;

    /// <summary>
    /// Reads the cross-reference sections of the first <paramref name="length"/> bytes of a file.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="length">The length of the part to read.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The file.</returns>
    public static PdfFile Read(byte[] pdf, int length, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(budget);
        if (!pdf.AsSpan(0, length).StartsWith("%PDF-"u8))
        {
            throw PdfStructureException.Malformed("The file does not begin with its header %PDF-.");
        }

        var keyword = pdf.AsSpan(0, length).LastIndexOf("startxref"u8);
        budget.Bytes(length - Math.Max(keyword, 0));
        if (keyword < 0)
        {
            throw PdfStructureException.Malformed("No startxref.");
        }

        var parser = new PdfParser(pdf, keyword + "startxref".Length, length, budget);
        var file = new PdfFile(pdf, length, budget) { StartXref = parser.ReadInteger() };
        var visited = new HashSet<long>();

        // Each section is merged as it is read, newest first, so an entry of an older section never replaces a newer
        // one and no section's entries stay in memory after it (review R3-Q01): the file costs its distinct numbers.
        for (long? next = file.StartXref; next is { } at;)
        {
            var section = file.SectionAt(at, visited);
            file.AddTrailer(section);

            // A hybrid file's table names a cross-reference stream whose entries come after the table's own.
            if (section.StreamNumber < 0 && section.Trailer["XRefStm"] is { } stream)
            {
                if (!stream.TryInteger(out var streamAt))
                {
                    throw PdfStructureException.Malformed("/XRefStm is no integer.");
                }

                // A row "in use at offset 0" is an entry in use for pdf.js and PDFium, which keep it over whatever the
                // stream says of the number; taken as free here, the stream would place the number (review R6-D02).
                // No writer of hybrid files reserves numbers so.
                if (section.Reserves)
                {
                    throw PdfStructureException.Malformed("A hybrid file's table lists an object in use at offset 0.");
                }

                file._mergingStream = true;
                var hybrid = file.SectionAt(streamAt, visited, streamOnly: true);
                file.AddTrailer(hybrid);
                file._mergingStream = false;
                if (hybrid.Previous is { } own && own != section.Previous)
                {
                    throw PdfStructureException.Malformed("A hybrid file's cross-reference stream names sections of its own.");
                }
            }

            next = section.Previous;
            file._revision++;
        }

        budget.Bytes(file._entries.Count);
        foreach (var (number, kept) in file._entries)
        {
            if ((kept.Entry.InUse || kept.Former is not null) && number > file.HighestInUse)
            {
                file.HighestInUse = number;
            }
        }

        return file;
    }

    /// <summary>
    /// Adds the numbers a built value refers to.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="references">The numbers.</param>
    public static void Collect(PdfValue value, HashSet<int> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        foreach (var reference in References(value))
        {
            references.Add(reference.ObjectNumber);
        }
    }

    /// <summary>
    /// Finds the references in a built value, without recursion.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The references.</returns>
    public static IEnumerable<PdfValue> References(PdfValue value)
    {
        var pending = new Stack<PdfValue>();
        pending.Push(value);
        while (pending.TryPop(out var current))
        {
            switch (current.Kind)
            {
                case PdfValueKind.Reference:
                    yield return current;
                    break;
                case PdfValueKind.Array:
                    foreach (var item in current.Items)
                    {
                        pending.Push(item);
                    }

                    break;
                case PdfValueKind.Dictionary:
                    foreach (var item in current.Entries.Values)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Refuses a reference that names an object in use under another generation (review R6-Z01): for pdf.js the
    /// cross-reference is broken then, and it rebuilds the file from its text. A reference to a number not in use is the
    /// null object for every viewer.
    /// </summary>
    /// <param name="generation">The generation of the reference.</param>
    /// <param name="current">The current entry of the number it names.</param>
    public static void CheckGeneration(int generation, PdfXrefEntry? current)
    {
        if (current is { InUse: true } entry && entry.Generation != generation)
        {
            throw PdfStructureException.Malformed("A reference names an object under another generation than its own.");
        }
    }

    /// <summary>
    /// Gets the current entry of an object in use.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The entry, or <see langword="null"/> when the number is free or unknown.</returns>
    public PdfXrefEntry? Entry(int number) => _entries.TryGetValue(number, out var kept) && kept.Entry.InUse ? kept.Entry : null;

    /// <summary>
    /// Gets the entry of the last definition in use of a number: its current entry, or for a number a newer section
    /// freed the entry in use before the free one (review R3-X01, R6-Y02: an update defines it again under that
    /// generation).
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The entry, or <see langword="null"/> when the number was never in use.</returns>
    public PdfXrefEntry? LastEntryInUse(int number)
        => _entries.TryGetValue(number, out var kept) && LastEntry(kept) is { InUse: true } entry ? entry : null;

    /// <summary>
    /// Tells whether an object number is in use.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether it is.</returns>
    public bool InUse(int number) => Entry(number) is not null;

    /// <summary>
    /// Tells whether an object number is in use or was in use before a newer section freed it (review R3-X01): a
    /// definition an update adds for it changes that object.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether it is or was.</returns>
    public bool EverUsed(int number) => _entries.TryGetValue(number, out var kept) && (kept.Entry.InUse || kept.Former is not null);

    /// <summary>
    /// Tells whether a number is that of an object stream some entry of the file places an object in.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>Whether it is.</returns>
    public bool IsContainer(int number)
    {
        if (_containers is null)
        {
            _budget.Bytes(_entries.Count);
            _containers = [.. _entries.Values.Select(LastEntry).Where(static e => e.Type == 2).Select(static e => e.Value)];
            _budget.OffsetsKept(_containers.Count);
        }

        return _containers.Contains(number);
    }

    /// <summary>
    /// Reads the last definition of an object in use: its current one, or the one a newer section freed (review R3-X01:
    /// PDFium keeps that object).
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object, or <see langword="null"/> when the number was never in use.</returns>
    public PdfObject? LastDefinition(int number)
    {
        if (Get(number) is { } current)
        {
            return current;
        }

        if (!_entries.TryGetValue(number, out var kept) || kept.Former is not { } former)
        {
            return null;
        }

        if (!_formerObjects.TryGetValue(number, out var found))
        {
            _formerObjects[number] = found = ReadDefinition(number, former);
        }

        return found;
    }

    /// <summary>
    /// Reads the current definition of an object.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The object, or <see langword="null"/> when the number is not in use.</returns>
    public PdfObject? Get(int number)
    {
        if (_objects.TryGetValue(number, out var known))
        {
            return known;
        }

        if (Entry(number) is not { } entry)
        {
            return null;
        }

        var found = ReadDefinition(number, entry);
        _objects[number] = found;
        return found;
    }

    /// <summary>
    /// Follows a reference to the value it names; any other value stays as it is. A reference to a number not in use,
    /// or of another generation, is the null object.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The value it names.</returns>
    public PdfValue? Resolve(PdfValue? value)
    {
        if (value is not { IsReference: true })
        {
            return value;
        }

        return Get(value.ObjectNumber) is { } found && found.Generation == value.Generation ? found.Value : PdfValue.Null;
    }

    /// <summary>
    /// Decodes the data of a stream object of the file or of an update that follows it (both lie in the same bytes),
    /// within the budget.
    /// </summary>
    /// <param name="stream">The stream object.</param>
    /// <returns>The decoded data.</returns>
    public byte[] Decode(PdfObject stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.IsStream)
        {
            throw PdfStructureException.Malformed("An object is no stream.");
        }

        return Plain(stream) is { } plain
            ? PdfStreams.Decode(plain, 0, plain.Length, stream.Value, _budget)
            : PdfStreams.Decode(_pdf, stream.DataStart, stream.DataLength, stream.Value, _budget);
    }

    /// <summary>
    /// Opens an encrypted file that asks no password of a viewer, so its streams are read plain from now on. Only a
    /// tolerant reading does it (<see cref="PdfBudget.Tolerant"/>): the search of the texts.
    /// </summary>
    /// <returns>Whether the file is open: it is not encrypted, or the empty password opens it.</returns>
    public bool Unlock()
    {
        if (Resolve(Trailer["Encrypt"]) is not { IsDictionary: true } encrypt)
        {
            return true;
        }

        var identifier = Resolve(Trailer["ID"]) is { IsArray: true, Items.Count: > 0 } ids && Resolve(ids.Items[0]) is { Kind: PdfValueKind.String } first
            ? first.Bytes
            : [];
        _cipher = _budget.Tolerant ? PdfCipher.Open(encrypt, identifier) : null;
        return _cipher is not null;
    }

    /// <summary>
    /// Tells whether an object or a trailer of the file refers to a number: a viewer would follow that reference to
    /// a definition an update adds.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether one does.</returns>
    public bool IsReferenced(int number)
    {
        ScanReferences();
        return _references!.ContainsKey(number) || _trailerReferences!.Contains(number);
    }

    /// <summary>
    /// Tells how often the objects of the file refer to a number.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>The count.</returns>
    public int ReferenceCount(int number)
    {
        ScanReferences();
        return _references!.GetValueOrDefault(number);
    }

    /// <summary>
    /// Checks every object a viewer may read (review R6-A01, <see cref="ScanReferences"/>), whether or not a rule asked
    /// what refers to what, so no update is accepted over a signed version read in part.
    /// </summary>
    public void CheckObjects() => ScanReferences();

    /// <summary>
    /// The entry of a number's last definition: its current entry, or under a free one the last entry in use.
    /// </summary>
    /// <param name="kept">What the number has.</param>
    /// <returns>The entry.</returns>
    private static PdfXrefEntry LastEntry(Kept kept) => kept.Entry.InUse ? kept.Entry : kept.Former ?? kept.Entry;

    /// <summary>
    /// A stream length that must be written in the stream's dictionary (cross-reference streams).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private static long DirectLength(PdfValue? value)
        => value is not null && value.TryInteger(out var length) ? length : throw PdfStructureException.Malformed("A stream's /Length is no integer.");

    /// <summary>
    /// The length resolver of a <c>/Length</c> object itself: it must be an integer, so a stream there is refused
    /// before its own length is ever asked for (review R3-W01).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value of the stream found where a length was expected.</param>
    /// <returns>Never.</returns>
    private static long NoLengthOfALength(PdfValue? value) => throw PdfStructureException.Malformed("A stream's /Length names a stream.");

    /// <summary>
    /// Keeps the trailer of a section that has one of its own: a table's, or a cross-reference stream's that names the
    /// root (a hybrid file's stream only adds entries), or the first section's in any case.
    /// </summary>
    /// <param name="section">The section, read.</param>
    private void AddTrailer(PdfXrefSection section)
    {
        if (section.StreamNumber < 0 || section.Trailer["Root"] is not null || _trailers.Count == 0)
        {
            _trailers.Add(section.Trailer);
        }
    }

    /// <summary>
    /// Reads an object at the place an entry names.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="entry">The entry.</param>
    /// <returns>The object.</returns>
    private PdfObject ReadDefinition(int number, PdfXrefEntry entry)
    {
        var found = entry.Type == 1
            ? ReadInFile(number, entry, build: true, references: null, IndirectLength)
            : ObjectStream(entry.Value).Read(entry.Extra, build: true);
        return found.Number == number
            ? found
            : throw PdfStructureException.Malformed("An object stream holds another object where the cross-reference points.");
    }

    /// <summary>
    /// The data of a stream of an encrypted file that was opened, decrypted.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The plain data, or <see langword="null"/> when the file is read as it stands.</returns>
    private byte[]? Plain(PdfObject stream)
        => _cipher?.Decrypt(_pdf, stream.DataStart, stream.DataLength, stream.Number, stream.Generation, _budget);

    /// <summary>
    /// Takes an entry of a section read now: it becomes the number's entry unless a newer section already named it.
    /// The file may name at most <see cref="PdfLimits.MaxObjects"/> numbers in all its sections together. Under a newer
    /// free entry the newest older entry in use is kept as the number's last definition (review R3-X01). Within one
    /// revision a hybrid file's <c>/XRefStm</c> decides a number its table lists free, which is remembered
    /// (<see cref="CheckFreedByTable"/>); a number one revision lists in use
    /// and again at another place or free (a hybrid file's table and stream, or a section listing it twice) is
    /// refused: viewers would take different objects. Both free, whatever their generations, is no difference.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="entry">The entry.</param>
    private void Merge(int number, PdfXrefEntry entry)
    {
        if (_entries.TryGetValue(number, out var kept))
        {
            if (kept.Revision == _revision)
            {
                if (_mergingStream && !kept.Entry.InUse && entry.InUse)
                {
                    _entries[number] = kept with { Entry = entry };
                    _freedByTable.Add(number);
                    _budget.OffsetsKept(1);
                }
                else if ((kept.Entry.InUse || entry.InUse) && kept.Entry != entry && !_budget.Tolerant)
                {
                    throw PdfStructureException.Malformed("A revision lists an object at two places, or in use and free.");
                }
            }
            else if (kept.FormerRevision == _revision)
            {
                // A freed number's last definition came from this revision's table: its stream must agree.
                if (kept.Former != entry && !_budget.Tolerant)
                {
                    throw PdfStructureException.Malformed("A revision lists an object at two places, or in use and free.");
                }
            }
            else if (!kept.Entry.InUse && kept.Former is null && entry.InUse)
            {
                _entries[number] = kept with { Former = entry, FormerRevision = _revision };
            }

            return;
        }

        _entries[number] = new Kept(entry, _revision);
        if (_entries.Count > _budget.Limits.MaxObjects)
        {
            throw PdfStructureException.Limit("The file has too many objects.");
        }

        _budget.EntriesKept(1);
    }

    /// <summary>
    /// Reads every object in use and the last definition of each freed number, each where its entry says, with every slot
    /// of the object streams that hold them, and counts the numbers they refer to (the trailers' apart). Only the catalog
    /// and the root of the page tree are built: the scan costs time linear in the file and no memory per value.
    /// </summary>
    private void ScanReferences()
    {
        if (_references is not null)
        {
            return;
        }

        var trailers = new HashSet<int>();
        foreach (var trailer in _trailers)
        {
            Collect(trailer, trailers);
            CheckGenerations(trailer);
        }

        // Every reference counts for the check (review R3-W04), a number counted for the first time for its memory too;
        // the distinct numbers of a reading are at most those a file may have.
        var counts = new Dictionary<int, int>();
        void Count(int number)
        {
            var first = !counts.TryGetValue(number, out var count);
            _budget.Reference(first);
            if (first && counts.Count >= _budget.Limits.MaxObjects)
            {
                throw PdfStructureException.Limit("The file refers to too many numbers.");
            }

            counts[number] = count + 1;
        }

        // What a freed number's last definition names is no viewer's broken reference: its history may have used the
        // numbers again.
        void Follow(int number, int generation)
        {
            Count(number);
            CheckGeneration(generation, Entry(number));
        }

#pragma warning disable S1172 // Called in place of Follow, which takes both.
        void CountFormer(int number, int generation) => Count(number);
#pragma warning restore S1172

        var compressed = new Dictionary<int, Dictionary<int, int>>();
        foreach (var (number, kept) in _entries)
        {
            // A freed number's last definition counts too: PDFium keeps that object and follows its references.
            var entry = LastEntry(kept);
            _budget.Step();
            if (entry.Type == 1)
            {
                ReadInFile(number, entry, build: false, kept.Entry.InUse ? Follow : CountFormer, IndirectLength);
            }
            else if (entry.Type == 2)
            {
                if (!compressed.TryGetValue(entry.Value, out var slots))
                {
                    compressed[entry.Value] = slots = [];
                }

                if (!slots.TryAdd(entry.Extra, number))
                {
                    throw PdfStructureException.Malformed("An object stream holds another object where the cross-reference points.");
                }

                _budget.EntriesKept(1);
            }
        }

        foreach (var (container, slots) in compressed)
        {
            // Decoded once for the scan and let go: only the streams of the objects read later stay in memory.
            var stream = _streams.GetValueOrDefault(container) ?? OpenObjectStream(container);
            ReadSlots(stream, slots, number => InUse(number) ? Follow : CountFormer);
        }

        CheckFreedByTable(counts, trailers);
        CheckCatalog();
        _trailerReferences = trailers;
        _references = counts;
    }

    /// <summary>
    /// Reads every slot of an object stream once (review R6-A01): pdf.js reads them all when it opens the stream, and one
    /// it cannot read makes it give up the stream, whether or not an entry names the slot. What a slot no entry names
    /// refers to counts for nothing: it is no object of the file.
    /// </summary>
    /// <param name="stream">The object stream.</param>
    /// <param name="slots">The numbers the entries place in it, by index.</param>
    /// <param name="sinkOf">What counts the references of the object of a number.</param>
    private void ReadSlots(PdfObjectStream stream, Dictionary<int, int> slots, Func<int, Action<int, int>> sinkOf)
    {
        var named = 0;
        for (var index = 0; index < stream.Count; index++)
        {
            _budget.Step();
            var held = stream.NumberAt(index);
            Action<int, int>? sink = null;
            if (slots.TryGetValue(index, out var number))
            {
                named++;
                sink = number == held
                    ? sinkOf(number)
                    : throw PdfStructureException.Malformed("An object stream holds another object where the cross-reference points.");
            }

            stream.Read(index, build: false, sink);
            CheckHeld(stream.Container, held, index);
        }

        if (named != slots.Count)
        {
            throw PdfStructureException.Malformed("An index outside the object stream.");
        }
    }

    /// <summary>
    /// Refuses a number a hybrid file's table frees and its <c>/XRefStm</c> places when anything refers to it (review
    /// R6-A02): an object in use, the last definition of a freed number, a trailer, or an entry that places an object in
    /// it. For pdf.js the number is free: without the catalog, the page tree or an object stream it rebuilds the
    /// cross-reference from the text of the file, and without any other object it shows another document than PDFium. A
    /// number nothing refers to shows nothing in either.
    /// </summary>
    /// <param name="counts">The numbers the objects refer to.</param>
    /// <param name="trailers">The numbers the trailers refer to.</param>
    private void CheckFreedByTable(Dictionary<int, int> counts, HashSet<int> trailers)
    {
        foreach (var number in _freedByTable)
        {
            _budget.Step();
            if (counts.ContainsKey(number) || trailers.Contains(number) || IsContainer(number))
            {
                throw PdfStructureException.Malformed("A hybrid file's table frees an object its cross-reference stream places.");
            }
        }
    }

    /// <summary>
    /// Checks the catalog and the root of the page tree as pdf.js opens a file (review R6-A01): when one is no
    /// dictionary, or cannot be read with the token after it, pdf.js rebuilds the cross-reference from the text of the file.
    /// </summary>
    private void CheckCatalog() => CheckDictionary(CheckDictionary(Trailer["Root"])["Pages"]);

    /// <summary>
    /// Checks that a value is a dictionary, or names one pdf.js can read with the token after its object.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The dictionary.</returns>
    private PdfValue CheckDictionary(PdfValue? value)
    {
        var found = value is { IsReference: true } ? Get(value.ObjectNumber) : null;
        if (Resolve(value) is not { IsDictionary: true } dictionary || found is { IsStream: true })
        {
            throw PdfStructureException.Malformed("The catalog or the root of the page tree is no dictionary.");
        }

        if (found is { Container: < 0 })
        {
            CheckReadAhead(found);
        }

        return dictionary;
    }

    /// <summary>
    /// Checks the token after an object of the file, which pdf.js reads with it (<see cref="PdfParser.CheckReadAhead"/>).
    /// </summary>
    /// <param name="found">The object, built.</param>
    private void CheckReadAhead(PdfObject found) => new PdfParser(_pdf, found.End, Length, _budget).CheckReadAhead(1);

    /// <summary>
    /// Checks a number an object stream holds as pdf.js takes it (review R6-Z01): reading one object of the stream, it
    /// keeps every object of it whose entry's offset equals the stream's number, whatever the entry's type. So a number
    /// listed at another index than its entry names, or one that stands in the file at that very offset, would be another
    /// object for it; and a number whose free entry names the stream as the next free object, its generation being the
    /// index, would be in use (review R6-A01).
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <param name="number">The number it holds.</param>
    /// <param name="index">Where it holds it.</param>
    private void CheckHeld(int container, int number, int index)
    {
        if (!_entries.TryGetValue(number, out var kept))
        {
            return;
        }

        if (LastEntry(kept) is { InUse: true } entry && entry.Value == container && (entry.Type == 1 || entry.Extra != index))
        {
            throw PdfStructureException.Malformed("An object stream holds a number its entry places elsewhere.");
        }

        if (!kept.Entry.InUse && kept.Entry.Value == container && kept.Entry.Extra == index)
        {
            throw PdfStructureException.Malformed("An object stream holds a number whose free entry names that very place.");
        }
    }

    /// <summary>
    /// Checks the generations of the references in a built value (<see cref="CheckGeneration"/>).
    /// </summary>
    /// <param name="value">The value.</param>
    private void CheckGenerations(PdfValue value)
    {
        foreach (var reference in References(value))
        {
            CheckGeneration(reference.Generation, Entry(reference.ObjectNumber));
        }
    }

    /// <summary>
    /// Reads a cross-reference section at an offset: a table, or a cross-reference stream.
    /// </summary>
    /// <param name="at">The offset.</param>
    /// <param name="visited">The offsets read so far (a loop of <c>/Prev</c> is refused).</param>
    /// <param name="streamOnly">Whether only a cross-reference stream may stand there.</param>
    /// <returns>The section.</returns>
    private PdfXrefSection SectionAt(long at, HashSet<long> visited, bool streamOnly = false)
    {
        if (at < 0 || at >= Length || !visited.Add(at))
        {
            throw PdfStructureException.Malformed("A cross-reference offset is outside the file or loops.");
        }

        if (visited.Count > _budget.Limits.MaxSections)
        {
            throw PdfStructureException.Limit("The file has too many cross-reference sections.");
        }

        var parser = At((int)at);
        var start = parser.Position;
        if (!streamOnly && parser.TryReadKeyword("xref"u8))
        {
            return PdfXrefSection.ReadTable(parser, start, _budget, Merge, IsReserved);
        }

        var stream = PdfObject.Read(parser, build: true, references: null, DirectLength);
        if (!stream.IsStream || stream.Type != "XRef")
        {
            throw PdfStructureException.Malformed("No cross-reference where startxref or /Prev points.");
        }

        parser.CheckReadAhead(1);
        var data = PdfStreams.Decode(_pdf, stream.DataStart, stream.DataLength, stream.Value, _budget);
        return PdfXrefSection.ReadStream(start, stream.Number, stream.Value, data, _budget, Merge);
    }

    /// <summary>
    /// Tells whether a table's row "in use at offset 0, generation 0" of a number is a number its writer reserved and
    /// never wrote, free for every viewer (review R6-D02, <see cref="PdfXrefSection.ReadTable"/>): any number but the
    /// one the file's first object is written under. pdf.js, PDFium, MuPDF and qpdf read nothing at offset 0, but
    /// poppler reads on from there past the header's comments and takes the first object of the file when it carries
    /// that number, whatever the entries say of it; no writer reserves the number of an object it wrote.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <returns>Whether it is.</returns>
    private bool IsReserved(int number)
    {
        if (_firstNumber is null)
        {
            var parser = new PdfParser(_pdf, 0, Length, _budget);
            parser.SkipBlank();
            _firstNumber = parser.TryReadInteger(out var first) && first is >= 0 and <= int.MaxValue ? (int)first : -1;
        }

        return number != _firstNumber;
    }

    /// <summary>
    /// Reads an object at the offset its entry names; the header must name the same number and generation.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="entry">Its entry.</param>
    /// <param name="build">Whether to build the value.</param>
    /// <param name="references">Called with the numbers and generations it refers to.</param>
    /// <param name="length">Resolves a stream's <c>/Length</c>.</param>
    /// <returns>The object.</returns>
    private PdfObject ReadInFile(int number, PdfXrefEntry entry, bool build, Action<int, int>? references, Func<PdfValue?, long> length)
    {
        if (entry.Value >= Length)
        {
            throw PdfStructureException.Malformed("A cross-reference entry points outside the file.");
        }

        var found = (build ? _budget.Objects.Find(_pdf, entry.Value, Length) : null)
            ?? PdfObject.Read(At(entry.Value), build, references, length);
        if (found.Number != number || found.Generation != entry.Generation)
        {
            throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
        }

        CheckAlone(entry.Value, found.End);
        if (build)
        {
            _budget.Objects.Keep(_pdf, entry.Value, Length, found);
        }

        return found;
    }

    /// <summary>
    /// Refuses an object that holds where another entry points (review R3-V01): a cross-reference entry that points
    /// inside an object — into one of its literal strings, say — makes that string part of two objects, and a chain of
    /// such objects made the reading build the same bytes once per object. No writer lays objects over one another.
    /// </summary>
    /// <param name="offset">The offset the object's entry names.</param>
    /// <param name="end">The byte after the object as read.</param>
    private void CheckAlone(int offset, int end)
    {
        if (_offsets is null)
        {
            _offsets = [.. _entries.Values.Select(LastEntry).Where(static e => e.Type == 1).Select(static e => e.Value)];
            Array.Sort(_offsets);
            _budget.Bytes(_offsets.Length);
            _budget.OffsetsKept(_offsets.Length);
        }

        // The first offset after the object's own.
        var next = Array.BinarySearch(_offsets, offset + 1);
        next = next < 0 ? ~next : next;
        if (next < _offsets.Length && _offsets[next] < end)
        {
            throw PdfStructureException.Malformed("A cross-reference entry points inside another object.");
        }
    }

    /// <summary>
    /// Gets a decoded object stream, kept for later reads.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <returns>The object stream.</returns>
    private PdfObjectStream ObjectStream(int container)
    {
        if (!_streams.TryGetValue(container, out var stream))
        {
            _streams[container] = stream = OpenObjectStream(container);
        }

        return stream;
    }

    /// <summary>
    /// Decodes an object stream, which must stand in the file itself.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <returns>The object stream.</returns>
    private PdfObjectStream OpenObjectStream(int container)
    {
        if (Entry(container) is not { Type: 1 } entry)
        {
            throw PdfStructureException.Malformed("An object stream is not in the file.");
        }

        var kept = _budget.Objects.FindStream(_pdf, entry.Value, Length);
        var found = kept?.Container ?? PdfObject.Read(At(entry.Value), build: true, references: null, DirectOrInFileLength);
        if (found.Number != container || found.Generation != entry.Generation)
        {
            throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
        }

        CheckAlone(entry.Value, found.End);
        CheckReadAhead(found);
        if (kept is { } known)
        {
            return known.Stream;
        }

        var stream = PdfObjectStream.Open(_pdf, found, _budget, Plain(found));
        _budget.Objects.KeepStream(_pdf, entry.Value, Length, found, stream);
        return stream;
    }

    /// <summary>
    /// A parser at an offset; white space before an object is tolerated, nothing else.
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The parser.</returns>
    private PdfParser At(int offset)
    {
        var position = offset;
        while (position < Length && PdfParser.IsWhite(_pdf[position]))
        {
            position++;
        }

        return new PdfParser(_pdf, position, Length, _budget);
    }

    /// <summary>
    /// A stream length written directly or as an integer object in the file (object streams: nothing is decoded to
    /// learn it, so no chain of streams can form).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private long DirectOrInFileLength(PdfValue? value)
        => value is { IsReference: true } reference ? LengthObject(reference, inObjectStream: false) : DirectLength(value);

    /// <summary>
    /// A stream length written directly or as an integer object anywhere (in the file or in an object stream whose own
    /// length is written directly or as an integer object in the file).
    /// </summary>
    /// <param name="value">The <c>/Length</c> value.</param>
    /// <returns>The length.</returns>
    private long IndirectLength(PdfValue? value)
        => value is { IsReference: true } reference ? LengthObject(reference, inObjectStream: true) : DirectLength(value);

    /// <summary>
    /// Reads the integer object a <c>/Length</c> names (review R3-W01). It is read with a resolver that refuses a
    /// stream, so it never asks for another length in the file; an object stream holding it is opened with
    /// <see cref="DirectOrInFileLength"/>, which ends here again with a number in the file. The numbers under way are
    /// tracked: one named again while it is being resolved, or a chain longer than <see cref="MaxLengthChain"/>, is
    /// refused as unreadable, so no input can make the resolution loop or nest.
    /// </summary>
    /// <param name="reference">The reference to the length object.</param>
    /// <param name="inObjectStream">Whether the object may stand in an object stream.</param>
    /// <returns>The length.</returns>
    private long LengthObject(PdfValue reference, bool inObjectStream)
    {
        var number = reference.ObjectNumber;
        if (_resolvingLengths.Count >= MaxLengthChain || !_resolvingLengths.Add(number))
        {
            throw PdfStructureException.Malformed("A stream's /Length refers back to a length being read.");
        }

        try
        {
            var found = Entry(number) switch
            {
                { Type: 1 } entry => ReadInFile(number, entry, build: true, references: null, NoLengthOfALength),
                { Type: 2 } entry when inObjectStream => ObjectStream(entry.Value).Read(entry.Extra, build: true),
                _ => throw PdfStructureException.Malformed("A stream's /Length names no object the file holds where it may stand."),
            };
            if (found.Number != number)
            {
                throw PdfStructureException.Malformed("Another object stands where the cross-reference points.");
            }

            CheckGeneration(reference.Generation, Entry(number));

            // An object an earlier reading kept may be a stream: a length is an integer, never a stream.
            return found.IsStream ? throw PdfStructureException.Malformed("A stream's /Length names a stream.") : DirectLength(found.Value);
        }
        finally
        {
            _resolvingLengths.Remove(number);
        }
    }

    /// <summary>
    /// The entry a number has after the sections merged so far, the revision that gave it and, for a number that entry
    /// frees, the newest older entry in use (review R3-X01).
    /// </summary>
    /// <param name="Entry">The entry.</param>
    /// <param name="Revision">The revision (0 for the newest).</param>
    /// <param name="Former">The last entry in use under a free one, or null.</param>
    /// <param name="FormerRevision">The revision that gave it, or -1.</param>
    private readonly record struct Kept(PdfXrefEntry Entry, int Revision, PdfXrefEntry? Former = null, int FormerRevision = -1);
}
