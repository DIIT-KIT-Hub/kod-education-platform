using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Restricts what the incremental update of a PAdES signature may change (review H2, the "shadow attacks" on PDF
/// signatures): the update may add the signature, its field and widget, the document security store and appearance
/// streams, and may redefine the catalog, a page (for its annotations), the form, a signature field and the document
/// information — but never a stream of the signed version (page contents, fonts, images), what a page or the page tree
/// shows, the catalog's pages, optional content or actions, a form field's value, nor point its cross-reference at an
/// object of the signed version. A visible signature's own appearance is the signer's drawing and stays allowed.
/// </summary>
internal static partial class PdfIncrement
{
    /// <summary>The keys of the document information dictionary.</summary>
    private static readonly HashSet<string> InfoKeys = new(StringComparer.Ordinal)
    {
        "Title", "Author", "Subject", "Keywords", "Creator", "Producer", "CreationDate", "ModDate", "Trapped",
    };

    /// <summary>The annotation subtypes other than a widget: each draws over the page.</summary>
    private static readonly HashSet<string> DrawingAnnotations = new(StringComparer.Ordinal)
    {
        "Text", "Link", "FreeText", "Line", "Square", "Circle", "Polygon", "PolyLine", "Highlight", "Underline",
        "Squiggly", "StrikeOut", "Stamp", "Caret", "Ink", "Popup", "FileAttachment", "Sound", "Movie", "Screen",
        "PrinterMark", "TrapNet", "Watermark", "3D", "Redact", "RichMedia", "Projection",
    };

    /// <summary>The catalog entries that decide what is shown or done when the document opens.</summary>
    private static readonly string[] CatalogKeys = ["OCProperties", "OpenAction", "AA", "Names"];

    /// <summary>The page entries that decide what the page shows.</summary>
    private static readonly string[] PageKeys = ["Contents", "Resources", "MediaBox", "CropBox", "Rotate", "Parent", "AA", "Group", "UserUnit"];

    /// <summary>The page tree entries that decide which pages there are.</summary>
    private static readonly string[] PagesKeys = ["Kids", "Count", "Resources", "MediaBox", "CropBox", "Rotate"];

    /// <summary>
    /// Checks the incremental update that follows the signed version.
    /// </summary>
    /// <param name="pdf">The whole signed file.</param>
    /// <param name="basisLength">The length of the signed version the update follows.</param>
    /// <returns>Whether the update changes nothing the signed version shows.</returns>
    public static bool IsHarmless(byte[] pdf, int basisLength)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        var text = Encoding.Latin1.GetString(pdf);

        // The signed version's objects only inform the comparison: one that cannot be read counts as absent.
        var basis = Objects(text, 0, basisLength, strict: false) ?? [];
        if (Objects(text, basisLength, text.Length) is not { } update || !CrossReferencesStayInside(text, basisLength, basis, update))
        {
            return false;
        }

        var catalog = basis.Values.LastOrDefault(static o => TypeOf(o) == "Catalog");
        return update.All(entry => Allowed(entry.Key, entry.Value, basis, update, catalog));
    }

    /// <summary>
    /// Checks what follows the bytes a signature covers: only the validation data a signer adds after signing (PAdES
    /// B-LT: the document security store with the certificates and revocation answers, ETSI EN 319 142-1 §5.4). The
    /// updates may add new objects and write the catalog again with nothing changed but its <c>/DSS</c>, and the
    /// document information; they never redefine another object of the signed bytes, point a cross-reference at an
    /// older definition or make anything but a catalog the root. New objects are reachable only through the store,
    /// which shows nothing.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="signedLength">Where the bytes the newest signature covers end.</param>
    /// <returns>Whether the rest of the file is validation data only.</returns>
    public static bool IsValidationData(byte[] pdf, int signedLength)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        var text = Encoding.Latin1.GetString(pdf);
        var signed = Objects(text, 0, signedLength, strict: false) ?? [];
        if (Objects(text, signedLength, text.Length) is not { Count: > 0 } tail
            || !CrossReferencesStayInside(text, signedLength, signed, tail)
            || text.IndexOf("/ByteRange", signedLength, StringComparison.Ordinal) >= 0)
        {
            return false;
        }

        var catalog = signed.Values.LastOrDefault(static o => TypeOf(o) == "Catalog");
        foreach (Match root in RootEntry().Matches(text, signedLength))
        {
            var number = int.Parse(root.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            if (TypeOf(tail.GetValueOrDefault(number) ?? signed.GetValueOrDefault(number) ?? new PdfObject(string.Empty, null, false, null)) != "Catalog")
            {
                return false;
            }
        }

        return tail.All(entry => IsValidationObject(entry.Key, entry.Value, signed, catalog));
    }

    /// <summary>
    /// Decides whether one object of the update is allowed.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="value">The object as the update defines it.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <param name="catalog">The catalog of the signed version.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool Allowed(int number, PdfObject value, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update, PdfObject? catalog)
    {
        var type = TypeOf(value);
        var subtype = NameOf(value.Entries, "Subtype");
        if (type == "Annot" && subtype != "Widget")
        {
            return false;
        }

        if (subtype is not null && DrawingAnnotations.Contains(subtype) && !value.IsStream)
        {
            return false;
        }

        if (IsFieldOrWidget(value) && !IsSignatureField(value, basis, update))
        {
            return false;
        }

        if (type == "Catalog")
        {
            return catalog is not null && Same(value, catalog, CatalogKeys) && SamePageTree(value, catalog, basis, update);
        }

        if (!basis.TryGetValue(number, out var was))
        {
            // A new object: never a page of its own, and a page tree node only as an exact copy of one of the signed
            // version (some signers copy the root of the page tree when they write the catalog again).
            return type switch
            {
                "Page" => false,
                "Pages" => basis.Values.Any(o => TypeOf(o) == "Pages" && Same(value, o, PagesKeys)),
                _ => true,
            };
        }

        if (was.IsStream)
        {
            return value.IsStream && type == "Metadata" && TypeOf(was) == "Metadata";
        }

        if (value.IsStream)
        {
            return false;
        }

        if (type == "Page")
        {
            return TypeOf(was) == type && Same(value, was, PageKeys)
                && GrowsBySignatures(value.Entries?.GetValueOrDefault("Annots"), was.Entries?.GetValueOrDefault("Annots"), basis, update);
        }

        if (type == "Pages")
        {
            return TypeOf(was) == type && Same(value, was, PagesKeys);
        }

        if (IsFieldOrWidget(value))
        {
            return IsFieldOrWidget(was) && IsSignatureField(was, basis, basis);
        }

        if (value.Entries is { } entries && was.Entries is { } before)
        {
            if (entries.ContainsKey("Fields") && before.ContainsKey("Fields") && type is null)
            {
                return true;
            }

            return entries.Keys.All(InfoKeys.Contains) && before.Keys.All(InfoKeys.Contains);
        }

        // An array (the annotations of a page, the fields of the form) only grows, and only by signature fields.
        return Elements(value.Body) is not null && Elements(was.Body) is not null && GrowsBySignatures(value.Body, was.Body, basis, update);
    }

    /// <summary>
    /// Decides whether one object written after the signed bytes is validation data.
    /// </summary>
    /// <param name="number">The object number.</param>
    /// <param name="value">The object.</param>
    /// <param name="signed">The objects of the signed bytes.</param>
    /// <param name="catalog">The catalog of the signed bytes.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsValidationObject(int number, PdfObject value, Dictionary<int, PdfObject> signed, PdfObject? catalog)
    {
        if (TypeOf(value) == "Catalog")
        {
            // The catalog again, with nothing changed but the store.
            if (catalog?.Entries is not { } was || value.Entries is not { } now)
            {
                return false;
            }

            var keys = now.Keys.Where(static k => k != "DSS").ToHashSet(StringComparer.Ordinal);
            return keys.SetEquals(was.Keys.Where(static k => k != "DSS"))
                && keys.All(k => string.Equals(Normalize(now[k]), Normalize(was[k]), StringComparison.Ordinal));
        }

        if (!signed.TryGetValue(number, out var before))
        {
            return TypeOf(value) is not ("Page" or "Pages" or "Annot" or "Sig" or "DocTimeStamp");
        }

        // The document information may be written again (its dates); no other object of the signed bytes.
        return !value.IsStream && !before.IsStream
            && value.Entries is { } entries && entries.Keys.All(InfoKeys.Contains)
            && before.Entries is { } old && old.Keys.All(InfoKeys.Contains);
    }

    /// <summary>
    /// Checks that a catalog keeps the page tree of the signed version: the same root, or a copy of it with the same
    /// pages.
    /// </summary>
    /// <param name="now">The update's catalog.</param>
    /// <param name="was">The signed version's catalog.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <returns>Whether it does.</returns>
    private static bool SamePageTree(PdfObject now, PdfObject was, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update)
    {
        var root = now.Entries?.GetValueOrDefault("Pages");
        var signedRoot = was.Entries?.GetValueOrDefault("Pages");
        if (string.Equals(root, signedRoot, StringComparison.Ordinal))
        {
            return true;
        }

        return root is not null && signedRoot is not null
            && Reference(root) is { } number && Reference(signedRoot) is { } signedNumber
            && (update.GetValueOrDefault(number) ?? basis.GetValueOrDefault(number)) is { } copy
            && basis.GetValueOrDefault(signedNumber) is { } original
            && TypeOf(copy) == "Pages" && TypeOf(original) == "Pages" && Same(copy, original, PagesKeys);
    }

    /// <summary>
    /// Checks that a list of annotations or fields keeps every earlier element and adds only signature fields.
    /// </summary>
    /// <param name="now">The list in the update: an array or a reference to one.</param>
    /// <param name="was">The list in the signed version, or null when there was none.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <returns>Whether it does.</returns>
    private static bool GrowsBySignatures(string? now, string? was, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update)
    {
        if (now is null)
        {
            return was is null;
        }

        var after = Elements(Reference(now) is { } a ? (update.GetValueOrDefault(a) ?? basis.GetValueOrDefault(a))?.Body ?? string.Empty : now);
        var before = was is null ? [] : Elements(Reference(was) is { } b ? basis.GetValueOrDefault(b)?.Body ?? string.Empty : was);
        return after is not null && before is not null && before.All(after.Contains)
            && after.Except(before).All(r => Reference(r) is { } target
                && (update.GetValueOrDefault(target) ?? basis.GetValueOrDefault(target)) is { } added
                && IsSignatureField(added, basis, update));
    }

    /// <summary>
    /// Checks the update's cross-reference: every object it lists is defined in the update or is the current
    /// definition of the signed version (never an older one), no object of the signed version is freed, and there is a
    /// cross-reference at all.
    /// </summary>
    /// <param name="text">The whole file.</param>
    /// <param name="basisLength">The length of the signed version.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <returns>Whether the cross-reference is acceptable.</returns>
    private static bool CrossReferencesStayInside(string text, int basisLength, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update)
    {
        var found = false;
        foreach (Match table in TableKeyword().Matches(text, basisLength))
        {
            found = true;
            var at = table.Index + table.Length;
            var end = text.IndexOf("trailer", at, StringComparison.Ordinal);
            if (end < 0)
            {
                return false;
            }

            var tokens = text[at..end].Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < tokens.Length;)
            {
                if (i + 1 >= tokens.Length || !int.TryParse(tokens[i], CultureInfo.InvariantCulture, out var first)
                    || !int.TryParse(tokens[i + 1], CultureInfo.InvariantCulture, out var count) || count < 0)
                {
                    return false;
                }

                i += 2;
                for (var k = 0; k < count; k++, i += 3)
                {
                    if (i + 2 >= tokens.Length || !long.TryParse(tokens[i], CultureInfo.InvariantCulture, out var offset))
                    {
                        return false;
                    }

                    var number = first + k;
                    if ((tokens[i + 2] == "n" && !DefinedAt(text, basisLength, offset, number, basis))
                        || (tokens[i + 2] == "f" && number > 0 && basis.ContainsKey(number)))
                    {
                        return false;
                    }
                }
            }
        }

        foreach (var stream in update.Values.Where(static o => TypeOf(o) == "XRef"))
        {
            found = true;
            if (stream.Data is not { } data || !StreamEntriesStayInside(text, basisLength, stream, Encoding.Latin1.GetBytes(data), basis, update))
            {
                return false;
            }
        }

        return found;
    }

    /// <summary>
    /// Checks the entries of a cross-reference stream.
    /// </summary>
    /// <param name="text">The whole file.</param>
    /// <param name="basisLength">The length of the signed version.</param>
    /// <param name="stream">The cross-reference stream.</param>
    /// <param name="data">Its decoded data.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <returns>Whether every entry is acceptable.</returns>
    private static bool StreamEntriesStayInside(string text, int basisLength, PdfObject stream, byte[] data, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update)
    {
        if (Numbers(stream.Entries?.GetValueOrDefault("W")) is not [var w0, var w1, var w2] || w0 < 0 || w1 < 0 || w2 < 0 || w0 + w1 + w2 == 0)
        {
            return false;
        }

        var index = Numbers(stream.Entries?.GetValueOrDefault("Index"))
            ?? (Numbers(stream.Entries?.GetValueOrDefault("Size")) is [var size] ? [0, size] : null);
        if (index is null || index.Count % 2 != 0)
        {
            return false;
        }

        var width = w0 + w1 + w2;
        var row = 0;
        for (var pair = 0; pair < index.Count; pair += 2)
        {
            for (var k = 0; k < index[pair + 1]; k++, row++)
            {
                if ((row + 1) * width > data.Length)
                {
                    return false;
                }

                var at = row * width;
                var kind = w0 == 0 ? 1 : Field(data, at, w0);
                var second = Field(data, at + w0, w1);
                var number = index[pair] + k;
                var acceptable = kind switch
                {
                    0 => number == 0 || !basis.ContainsKey(number),
                    1 => DefinedAt(text, basisLength, second, number, basis),
                    2 => update.TryGetValue(number, out var inUpdate)
                        ? inUpdate.Container == second
                        : basis.TryGetValue(number, out var inBasis) && inBasis.Container == second,
                    _ => true,
                };
                if (!acceptable)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Reads a big-endian field of a cross-reference stream row.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <param name="at">The first byte.</param>
    /// <param name="width">The width in bytes.</param>
    /// <returns>The value.</returns>
    private static long Field(byte[] data, int at, int width)
    {
        long value = 0;
        for (var i = 0; i < width; i++)
        {
            value = (value << 8) | data[at + i];
        }

        return value;
    }

    /// <summary>
    /// Checks that an object of the given number starts at an offset inside the update, or that the offset is that of
    /// the object's current definition in the signed version.
    /// </summary>
    /// <param name="text">The whole file.</param>
    /// <param name="basisLength">The length of the signed version.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="number">The object number.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <returns>Whether it does.</returns>
    private static bool DefinedAt(string text, int basisLength, long offset, int number, Dictionary<int, PdfObject> basis)
    {
        if (offset < basisLength)
        {
            return basis.TryGetValue(number, out var current) && current.Offset == offset;
        }

        if (offset >= text.Length)
        {
            return false;
        }

        var header = ObjectHeader().Match(text, (int)offset);
        return header.Success && header.Index == offset
            && int.TryParse(header.Groups[1].ValueSpan, CultureInfo.InvariantCulture, out var found) && found == number;
    }

    /// <summary>
    /// Reads the objects defined in a part of the file, those of its object streams included; a later definition of a
    /// number replaces an earlier one.
    /// </summary>
    /// <param name="text">The whole file.</param>
    /// <param name="from">The start of the part.</param>
    /// <param name="to">The end of the part.</param>
    /// <param name="strict">Whether an object or object stream that cannot be read makes the whole part unreadable.</param>
    /// <returns>The objects by number, or null when the part cannot be read.</returns>
    private static Dictionary<int, PdfObject>? Objects(string text, int from, int to, bool strict = true)
    {
        var objects = new Dictionary<int, PdfObject>();
        var at = from;
        while (at < to)
        {
            var header = ObjectHeader().Match(text, at, to - at);
            if (!header.Success)
            {
                break;
            }

            var start = header.Index + header.Length;
            var end = text.IndexOf("endobj", start, to - start, StringComparison.Ordinal);
            if (end < 0)
            {
                return strict ? null : objects;
            }

            var number = int.Parse(header.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            var value = Parse(text, start, end) with { Offset = header.Index };
            objects[number] = value;
            if (TypeOf(value) == "ObjStm")
            {
                if (!Unpack(number, value, objects) && strict)
                {
                    return null;
                }
            }
            else if (TypeOf(value) == "XRef" && value.Data is null && strict)
            {
                return null;
            }

            at = end + "endobj".Length;
        }

        return objects;
    }

    /// <summary>
    /// Parses one object's body: a dictionary (with its stream, decoded when it is an object or cross-reference stream)
    /// or another value.
    /// </summary>
    /// <param name="text">The whole file.</param>
    /// <param name="start">The start of the body.</param>
    /// <param name="end">The start of <c>endobj</c>.</param>
    /// <returns>The object.</returns>
    private static PdfObject Parse(string text, int start, int end)
    {
        var position = start;
        var value = ReadValue(text, ref position, end);
        var entries = value is not null && value.StartsWith("<<", StringComparison.Ordinal) ? Entries(value) : null;
        var rest = text.AsSpan(position, end - position).TrimStart();
        if (entries is null || !rest.StartsWith("stream", StringComparison.Ordinal))
        {
            return new PdfObject(value ?? string.Empty, entries, IsStream: false, Data: null);
        }

        var type = NameOf(entries, "Type");
        string? data = null;
        if (type is "ObjStm" or "XRef")
        {
            var dataStart = end - rest.Length + "stream".Length;
            if (dataStart < end && text[dataStart] == '\r')
            {
                dataStart++;
            }

            if (dataStart < end && text[dataStart] == '\n')
            {
                dataStart++;
            }

            var dataEnd = text.LastIndexOf("endstream", end - 1, end - dataStart, StringComparison.Ordinal);

            // The end of line before "endstream" is no part of the data.
            if (dataEnd > dataStart && text[dataEnd - 1] == '\n')
            {
                dataEnd--;
            }

            if (dataEnd > dataStart && text[dataEnd - 1] == '\r')
            {
                dataEnd--;
            }

            if (dataEnd > dataStart)
            {
                data = Decode(entries, Encoding.Latin1.GetBytes(text[dataStart..dataEnd]));
            }
        }

        return new PdfObject(value!, entries, IsStream: true, data);
    }

    /// <summary>
    /// Adds the objects of an object stream.
    /// </summary>
    /// <param name="container">The object stream's number.</param>
    /// <param name="stream">The object stream.</param>
    /// <param name="objects">The objects to add to.</param>
    /// <returns>Whether it could be read.</returns>
    private static bool Unpack(int container, PdfObject stream, Dictionary<int, PdfObject> objects)
    {
        if (stream.Data is not { } data
            || Numbers(stream.Entries?.GetValueOrDefault("N")) is not [var count]
            || Numbers(stream.Entries?.GetValueOrDefault("First")) is not [var first]
            || first > data.Length)
        {
            return false;
        }

        var header = data[..first].Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (header.Length < count * 2)
        {
            return false;
        }

        var pairs = new List<(int Number, int Offset)>();
        for (var i = 0; i < count; i++)
        {
            if (!int.TryParse(header[2 * i], CultureInfo.InvariantCulture, out var number)
                || !int.TryParse(header[(2 * i) + 1], CultureInfo.InvariantCulture, out var offset)
                || first + offset > data.Length)
            {
                return false;
            }

            pairs.Add((number, first + offset));
        }

        for (var i = 0; i < pairs.Count; i++)
        {
            var end = i + 1 < pairs.Count ? Math.Max(pairs[i + 1].Offset, pairs[i].Offset) : data.Length;
            objects[pairs[i].Number] = Parse(data, pairs[i].Offset, end) with { Container = container };
        }

        return true;
    }

    /// <summary>
    /// Decodes the data of a stream compressed with Flate (and a PNG predictor), the only filter object and
    /// cross-reference streams use in practice.
    /// </summary>
    /// <param name="entries">The stream's dictionary.</param>
    /// <param name="raw">The raw data.</param>
    /// <returns>The decoded data as Latin-1 text, or null.</returns>
    private static string? Decode(Dictionary<string, string> entries, byte[] raw)
    {
        var filter = entries.GetValueOrDefault("Filter");
        byte[] data;
        if (filter is null)
        {
            data = raw;
        }
        else if (filter is "/FlateDecode" or "[/FlateDecode]")
        {
            try
            {
                using var input = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
                using var output = new MemoryStream();
                input.CopyTo(output);
                data = output.ToArray();
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        if (entries.GetValueOrDefault("DecodeParms") is { } parameters && Entries(parameters) is { } decode
            && Numbers(decode.GetValueOrDefault("Predictor")) is [var predictor] && predictor >= 10)
        {
            var columns = Numbers(decode.GetValueOrDefault("Columns")) is [var c] ? c : 1;
            if (Unpredict(data, columns) is not { } plain)
            {
                return null;
            }

            data = plain;
        }

        return Encoding.Latin1.GetString(data);
    }

    /// <summary>
    /// Reverses the PNG predictors of one byte per pixel (the cross-reference streams').
    /// </summary>
    /// <param name="data">The predicted rows, each with its filter byte.</param>
    /// <param name="columns">The bytes per row.</param>
    /// <returns>The plain rows, or null.</returns>
    private static byte[]? Unpredict(byte[] data, int columns)
    {
        if (columns <= 0 || data.Length % (columns + 1) != 0)
        {
            return null;
        }

        var rows = data.Length / (columns + 1);
        var plain = new byte[rows * columns];
        for (var r = 0; r < rows; r++)
        {
            var filter = data[r * (columns + 1)];
            if (filter > 4)
            {
                return null;
            }

            for (var c = 0; c < columns; c++)
            {
                int raw = data[(r * (columns + 1)) + 1 + c];
                int left = c > 0 ? plain[(r * columns) + c - 1] : 0;
                int up = r > 0 ? plain[((r - 1) * columns) + c] : 0;
                int corner = r > 0 && c > 0 ? plain[((r - 1) * columns) + c - 1] : 0;
                var predicted = filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => 0,
                };
                plain[(r * columns) + c] = (byte)(raw + predicted);
            }
        }

        return plain;
    }

    /// <summary>
    /// The Paeth predictor of PNG.
    /// </summary>
    /// <param name="left">The byte on the left.</param>
    /// <param name="up">The byte above.</param>
    /// <param name="corner">The byte above on the left.</param>
    /// <returns>The prediction.</returns>
    private static int Paeth(int left, int up, int corner)
    {
        var p = left + up - corner;
        var (pa, pb, pc) = (Math.Abs(p - left), Math.Abs(p - up), Math.Abs(p - corner));
        if (pa <= pb && pa <= pc)
        {
            return left;
        }

        return pb <= pc ? up : corner;
    }

    /// <summary>
    /// Reads one value: a dictionary, an array, a string, a name, a number or an indirect reference.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position, moved past the value.</param>
    /// <param name="end">The end of the text to read.</param>
    /// <returns>The value's text, or null at the end.</returns>
    private static string? ReadValue(string text, ref int position, int end)
    {
        SkipBlank(text, ref position, end);
        if (position >= end)
        {
            return null;
        }

        var start = position;
        var c = text[position];
        if (c == '<' && position + 1 < end && text[position + 1] == '<')
        {
            position += 2;
            while (true)
            {
                SkipBlank(text, ref position, end);
                if (position >= end)
                {
                    return text[start..end];
                }

                if (text[position] == '>' && position + 1 < end && text[position + 1] == '>')
                {
                    position += 2;
                    return text[start..position];
                }

                if (ReadValue(text, ref position, end) is null)
                {
                    return text[start..end];
                }
            }
        }

        if (c == '[')
        {
            position++;
            while (true)
            {
                SkipBlank(text, ref position, end);
                if (position >= end)
                {
                    return text[start..end];
                }

                if (text[position] == ']')
                {
                    position++;
                    return text[start..position];
                }

                if (ReadValue(text, ref position, end) is null)
                {
                    return text[start..end];
                }
            }
        }

        if (c == '(')
        {
            var depth = 0;
            for (; position < end; position++)
            {
                if (text[position] == '\\')
                {
                    position++;
                }
                else if (text[position] == '(')
                {
                    depth++;
                }
                else if (text[position] == ')' && --depth == 0)
                {
                    position++;
                    break;
                }
            }

            return text[start..Math.Min(position, end)];
        }

        if (c == '<')
        {
            var close = text.IndexOf('>', position, end - position);
            position = close < 0 ? end : close + 1;
            return text[start..position];
        }

        position++;
        while (position < end && !IsDelimiter(text[position]) && !char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        // An indirect reference: "12 0 R".
        if (Reference().Match(text, start, Math.Min(end, start + 32) - start) is { Success: true } reference && reference.Index == start)
        {
            position = start + reference.Length;
        }

        return text[start..position];
    }

    /// <summary>
    /// Skips white space and comments.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position.</param>
    /// <param name="end">The end.</param>
    private static void SkipBlank(string text, ref int position, int end)
    {
        while (position < end)
        {
            if (char.IsWhiteSpace(text[position]) || text[position] == '\0')
            {
                position++;
            }
            else if (text[position] == '%')
            {
                while (position < end && text[position] is not ('\r' or '\n'))
                {
                    position++;
                }
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>
    /// Tells whether a character delimits a token.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsDelimiter(char c) => c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

    /// <summary>
    /// Reads the top-level entries of a dictionary, each value normalized.
    /// </summary>
    /// <param name="dictionary">The dictionary's text.</param>
    /// <returns>The entries, or null when it is no dictionary.</returns>
    private static Dictionary<string, string>? Entries(string dictionary)
    {
        if (!dictionary.StartsWith("<<", StringComparison.Ordinal))
        {
            return null;
        }

        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var end = dictionary.EndsWith(">>", StringComparison.Ordinal) ? dictionary.Length - 2 : dictionary.Length;
        var position = 2;
        while (ReadValue(dictionary, ref position, end) is { } key)
        {
            if (!key.StartsWith('/') || ReadValue(dictionary, ref position, end) is not { } value)
            {
                break;
            }

            entries[key[1..]] = Normalize(value);
        }

        return entries;
    }

    /// <summary>
    /// Reads the elements of an array.
    /// </summary>
    /// <param name="array">The array's text.</param>
    /// <returns>The normalized elements, or null when it is no array.</returns>
    private static List<string>? Elements(string array)
    {
        if (!array.StartsWith('[') || !array.EndsWith(']'))
        {
            return null;
        }

        var elements = new List<string>();
        var position = 1;
        while (ReadValue(array, ref position, array.Length - 1) is { } element)
        {
            elements.Add(Normalize(element));
        }

        return elements;
    }

    /// <summary>
    /// Reads the numbers of a value: a number or an array of numbers.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The numbers, or null.</returns>
    private static List<int>? Numbers(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var parts = value.Trim('[', ']').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var numbers = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>
    /// Reads the object number of an indirect reference.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The number, or null.</returns>
    private static int? Reference(string value)
        => Reference().Match(value) is { Success: true, Index: 0 } match && match.Length == value.Length
            ? int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)
            : null;

    /// <summary>
    /// Normalizes a value's text for comparison: white space collapsed and dropped around delimiters.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The normalized text.</returns>
    private static string Normalize(string value) => AroundDelimiters().Replace(Blank().Replace(value.Trim(), " "), "$1");

    /// <summary>
    /// Compares entries of two definitions.
    /// </summary>
    /// <param name="now">The update's definition.</param>
    /// <param name="was">The signed version's definition.</param>
    /// <param name="keys">The entries to compare.</param>
    /// <returns>Whether every entry is the same (or absent in both).</returns>
    private static bool Same(PdfObject now, PdfObject was, string[] keys)
        => keys.All(key => string.Equals(now.Entries?.GetValueOrDefault(key), was.Entries?.GetValueOrDefault(key), StringComparison.Ordinal));

    /// <summary>
    /// Reads a name entry.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="key">The key.</param>
    /// <returns>The name without its slash, or null.</returns>
    private static string? NameOf(Dictionary<string, string>? entries, string key)
        => entries?.GetValueOrDefault(key) is ['/', .. var name] ? name : null;

    /// <summary>
    /// Reads the type of an object.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <returns>The type, or null.</returns>
    private static string? TypeOf(PdfObject value) => NameOf(value.Entries, "Type");

    /// <summary>
    /// Tells whether an object is a form field or a widget.
    /// </summary>
    /// <param name="value">The object.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsFieldOrWidget(PdfObject value)
        => value.Entries is { } entries && !value.IsStream && TypeOf(value) is null or "Annot"
            && (entries.ContainsKey("FT") || NameOf(entries, "Subtype") == "Widget" || (entries.ContainsKey("T") && entries.ContainsKey("Kids")));

    /// <summary>
    /// Tells whether a field or widget belongs to a signature field (its own field type or its parent's).
    /// </summary>
    /// <param name="value">The field or widget.</param>
    /// <param name="basis">The objects of the signed version.</param>
    /// <param name="update">The objects of the update.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsSignatureField(PdfObject value, Dictionary<int, PdfObject> basis, Dictionary<int, PdfObject> update)
    {
        var current = value;
        for (var depth = 0; depth < 8 && current.Entries is { } entries; depth++)
        {
            if (NameOf(entries, "FT") is { } fieldType)
            {
                return fieldType == "Sig";
            }

            if (entries.GetValueOrDefault("Parent") is not { } parent || Reference(parent) is not { } number
                || (update.GetValueOrDefault(number) ?? basis.GetValueOrDefault(number)) is not { } next)
            {
                return false;
            }

            current = next;
        }

        return false;
    }

    /// <summary>The header of an indirect object: number, generation, <c>obj</c>.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"(?<![0-9])([0-9]+)[ \t\r\n\f\0]+([0-9]+)[ \t\r\n\f\0]+obj(?![A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectHeader();

    /// <summary>The keyword of a cross-reference table.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"(?<![A-Za-z])xref[ \t]*(\r\n|\r|\n)", RegexOptions.CultureInvariant)]
    private static partial Regex TableKeyword();

    /// <summary>The root entry of a trailer or a cross-reference stream.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"/Root[ \t\r\n\f\0]*([0-9]+)[ \t\r\n\f\0]+[0-9]+[ \t\r\n\f\0]+R(?![A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex RootEntry();

    /// <summary>An indirect reference.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"([0-9]+)[ \t\r\n\f\0]+([0-9]+)[ \t\r\n\f\0]+R(?![A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex Reference();

    /// <summary>Runs of white space.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"[ \t\r\n\f\0]+", RegexOptions.CultureInvariant)]
    private static partial Regex Blank();

    /// <summary>White space around a delimiter.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@" ?([\[\]<>(){}/]) ?", RegexOptions.CultureInvariant)]
    private static partial Regex AroundDelimiters();

    /// <summary>
    /// One object of the file.
    /// </summary>
    /// <param name="Body">The value's text (a stream's dictionary without its data).</param>
    /// <param name="Entries">The entries of a dictionary, else null.</param>
    /// <param name="IsStream">Whether it is a stream.</param>
    /// <param name="Data">The decoded data of an object or cross-reference stream.</param>
    private sealed record PdfObject(string Body, Dictionary<string, string>? Entries, bool IsStream, string? Data)
    {
        /// <summary>Gets the offset of its header in the file, or -1 inside an object stream.</summary>
        public long Offset { get; init; } = -1;

        /// <summary>Gets the number of the object stream holding it, or -1.</summary>
        public long Container { get; init; } = -1;
    }
}
