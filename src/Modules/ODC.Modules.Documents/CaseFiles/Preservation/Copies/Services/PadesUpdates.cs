using System.Globalization;
using System.Text;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// The two updates that extend a signed PDF (ETSI EN 319 142-1 §5.4): the validation data in the document security store, and a
/// document time-stamp over the whole file. Each only adds bytes, and each is what <see cref="PdfIncrement"/> lets follow a
/// signature: nothing a page shows changes. No extension entry of the catalog and no <c>/VRI</c> is written.
/// </summary>
internal static class PadesUpdates
{
    /// <summary>
    /// The flags of the invisible widget: printed (as PDF/A asks) and locked.
    /// </summary>
    private const int WidgetFlags = 132;

    /// <summary>
    /// <c>/SigFlags</c>: there are signatures, and the file may only be appended to.
    /// </summary>
    private const int SignatureFlags = 3;

    /// <summary>
    /// The lists of the document security store and what goes into each.
    /// </summary>
    private static readonly (string Key, Func<CertificateEvidence, List<byte[]>> Values)[] Lists =
    [
        ("Certs", static e => e.Certificates),
        ("OCSPs", static e => e.OcspAnswers),
        ("CRLs", static e => e.RevocationLists),
    ];

    /// <summary>
    /// Adds validation data to the document security store. What it holds already stays and is not added twice.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="evidence">The data.</param>
    /// <returns>The new version, or the very file when there is nothing new.</returns>
    /// <exception cref="PdfStructureException">The structure of the file does not let it be extended.</exception>
    public static byte[] AddValidationData(byte[] pdf, CertificateEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(evidence);
        var file = Read(pdf);
        var (root, catalog) = CatalogOf(file);
        var store = file.Resolve(catalog["DSS"]);
        if (store is not (null or { Kind: PdfValueKind.Null } or { IsDictionary: true }))
        {
            throw PdfStructureException.Malformed("The document security store is no dictionary.");
        }

        using var revision = new PdfRevision(pdf, file);
        var entries = store is { IsDictionary: true } ? new Dictionary<string, PdfValue>(store.Entries, StringComparer.Ordinal) : new(StringComparer.Ordinal) { ["Type"] = PdfValue.NameOf("DSS") };
        var hasNew = false;
        foreach (var (key, values) in Lists)
        {
            var had = ItemsOf(file, store?[key]);
            var known = had.Select(item => StreamOf(file, item)).OfType<byte[]>().ToList();
            var added = values(evidence).Where(value => !known.Exists(k => k.AsSpan().SequenceEqual(value))).Select(revision.AddStream).ToList();
            if (added.Count > 0)
            {
                hasNew = true;
                entries[key] = PdfValue.ArrayOf([.. had, .. added]);
            }
        }

        if (!hasNew)
        {
            return pdf;
        }

        revision.Redefine(root, With(catalog, "DSS", revision.Add(PdfValue.DictionaryOf(entries))));
        return revision.Finish().Content;
    }

    /// <summary>
    /// Adds an invisible document time-stamp with room for its token.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="tokenSize">The room, in bytes.</param>
    /// <returns>The new version, whose token is still to be written, and what it covers.</returns>
    /// <exception cref="PdfStructureException">The structure of the file does not let it be extended.</exception>
    public static (byte[] Content, PdfByteRange Range) AddTimeStamp(byte[] pdf, int tokenSize)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        var file = Read(pdf);
        var (root, catalog) = CatalogOf(file);
        using var revision = new PdfRevision(pdf, file);
        var stamp = revision.AddTimeStamp(tokenSize);
        var number = revision.NewNumber();
        var field = PdfValue.ReferenceTo(number, 0);
        var page = FirstPage(file, catalog);
        var isShownOn = page is not null && AddToPage(file, revision, page, field);
        var widget = new Dictionary<string, PdfValue>(StringComparer.Ordinal)
        {
            ["Type"] = PdfValue.NameOf("Annot"),
            ["Subtype"] = PdfValue.NameOf("Widget"),
            ["FT"] = PdfValue.NameOf("Sig"),
            ["T"] = PdfValue.StringOf(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"ArchiveTimeStamp{number}")), -1, -1),
            ["V"] = stamp,
            ["Rect"] = PdfValue.ArrayOf([Integer(0), Integer(0), Integer(0), Integer(0)]),
            ["F"] = Integer(WidgetFlags),
        };
        if (isShownOn)
        {
            widget["P"] = PdfValue.ReferenceTo(page!.Number, page.Generation);
        }

        revision.AddAt(number, PdfValue.DictionaryOf(widget));
        AddToForm(file, revision, root, catalog, field);
        return revision.Finish();
    }

    /// <summary>
    /// Reads a file with the server's limits; an encrypted one is not extended.
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <returns>What the strict reader made of it.</returns>
    private static PdfFile Read(byte[] pdf)
    {
        var file = PdfFile.Read(pdf, pdf.Length, new PdfBudget(PdfLimits.Default));
        return file.Trailer["Encrypt"] is null ? file : throw PdfStructureException.Malformed("The file is encrypted.");
    }

    /// <summary>
    /// The catalog.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>Its number and value.</returns>
    private static (int Number, PdfValue Value) CatalogOf(PdfFile file)
        => file.Trailer["Root"] is { IsReference: true } root && file.Resolve(root) is { IsDictionary: true } catalog
            ? (root.ObjectNumber, catalog)
            : throw PdfStructureException.Malformed("The file has no catalog.");

    /// <summary>
    /// The items of a list that may be an object of its own or left out.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="list">The list.</param>
    /// <returns>The items.</returns>
    private static IReadOnlyList<PdfValue> ItemsOf(PdfFile file, PdfValue? list) => file.Resolve(list) switch
    {
        null or { Kind: PdfValueKind.Null } => [],
        { IsArray: true } array => array.Items,
        _ => throw PdfStructureException.Malformed("A list of the file is no array."),
    };

    /// <summary>
    /// The content of a stream a list names.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="item">The reference.</param>
    /// <returns>The content, or <see langword="null"/> when it names no stream.</returns>
    private static byte[]? StreamOf(PdfFile file, PdfValue item)
        => item.IsReference && file.Get(item.ObjectNumber) is { IsStream: true } stream ? file.Decode(stream) : null;

    /// <summary>
    /// The first page, found without recursion.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The page, or <see langword="null"/> when none can take an annotation.</returns>
    private static PdfObject? FirstPage(PdfFile file, PdfValue catalog)
    {
        var visited = new HashSet<int>();
        var waiting = new Stack<PdfValue>();
        waiting.Push(catalog["Pages"] ?? PdfValue.Null);
        while (waiting.TryPop(out var node))
        {
            if (!node.IsReference || !visited.Add(node.ObjectNumber) || file.Get(node.ObjectNumber) is not { IsStream: false, Value.IsDictionary: true } found
                || found.Generation != node.Generation)
            {
                continue;
            }

            if (found.Type == "Page")
            {
                return found;
            }

            var kids = file.Resolve(found.Value["Kids"])?.Items ?? [];
            for (var i = kids.Count - 1; i >= 0; i--)
            {
                waiting.Push(kids[i]);
            }
        }

        return null;
    }

    /// <summary>
    /// Adds the widget to the annotations of a page. A page whose list cannot grow by the rules stays as it is: the field alone
    /// is enough for the time-stamp.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="revision">The update.</param>
    /// <param name="page">The page.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>Whether it was added.</returns>
    private static bool AddToPage(PdfFile file, PdfRevision revision, PdfObject page, PdfValue widget)
    {
        var annotations = page.Value["Annots"];
        var items = file.Resolve(annotations);
        if (items is not (null or { Kind: PdfValueKind.Null } or { IsArray: true }) || items?.Items.Any(static i => !i.IsReference) == true)
        {
            return false;
        }

        var grown = PdfValue.ArrayOf([.. items?.Items ?? [], widget]);
        if (IsOwnList(file, annotations, items))
        {
            revision.Redefine(annotations!.ObjectNumber, grown);
        }
        else
        {
            revision.Redefine(page.Number, With(page.Value, "Annots", grown));
        }

        return true;
    }

    /// <summary>
    /// Adds the field to the form, which is made when the file has none.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="revision">The update.</param>
    /// <param name="root">The number of the catalog.</param>
    /// <param name="catalog">The catalog.</param>
    /// <param name="field">The field.</param>
    private static void AddToForm(PdfFile file, PdfRevision revision, int root, PdfValue catalog, PdfValue field)
    {
        var named = catalog["AcroForm"];
        if (file.Resolve(named) is not { Kind: not PdfValueKind.Null } form)
        {
            var made = new Dictionary<string, PdfValue>(StringComparer.Ordinal) { ["Fields"] = PdfValue.ArrayOf([field]), ["SigFlags"] = Integer(SignatureFlags) };
            revision.Redefine(root, With(catalog, "AcroForm", revision.Add(PdfValue.DictionaryOf(made))));
            return;
        }

        long flags = 0;
        var list = form["Fields"];
        var fields = file.Resolve(list);
        if (!form.IsDictionary || form["SigFlags"]?.TryInteger(out flags) == false
            || fields is not (null or { Kind: PdfValueKind.Null } or { IsArray: true }) || fields?.Items.Any(static i => !i.IsReference) == true)
        {
            throw PdfStructureException.Malformed("The form of the file cannot take a field.");
        }

        var changed = (flags & SignatureFlags) == SignatureFlags ? form : With(form, "SigFlags", Integer(flags | SignatureFlags));
        var grown = PdfValue.ArrayOf([.. fields?.Items ?? [], field]);
        if (IsOwnList(file, list, fields))
        {
            revision.Redefine(list!.ObjectNumber, grown);
        }
        else
        {
            changed = With(changed, "Fields", grown);
        }

        if (ReferenceEquals(changed, form))
        {
            return;
        }

        if (named!.IsReference)
        {
            revision.Redefine(named.ObjectNumber, changed);
        }
        else
        {
            revision.Redefine(root, With(catalog, "AcroForm", changed));
        }
    }

    /// <summary>
    /// Whether a list is an object of its own that nothing else refers to, so it may be written again.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="named">The list as its owner names it.</param>
    /// <param name="list">The list.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsOwnList(PdfFile file, PdfValue? named, PdfValue? list)
        => named is { IsReference: true } && list is { IsArray: true } && file.ReferenceCount(named.ObjectNumber) == 1;

    /// <summary>
    /// A dictionary with one entry changed.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value.</param>
    /// <returns>The new dictionary.</returns>
    private static PdfValue With(PdfValue dictionary, string key, PdfValue value)
        => PdfValue.DictionaryOf(new Dictionary<string, PdfValue>(dictionary.Entries, StringComparer.Ordinal) { [key] = value });

    /// <summary>
    /// A whole number.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    private static PdfValue Integer(long value) => PdfValue.NumberOf(value, isInteger: true);
}
