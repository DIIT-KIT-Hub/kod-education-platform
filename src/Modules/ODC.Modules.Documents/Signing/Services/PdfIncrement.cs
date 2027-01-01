namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Restricts what the incremental update of a PAdES signature may change (review H2, R3-T01: the "shadow attacks" on
/// PDF signatures). Both the signed version and the update are read as a viewer reads them — through the
/// cross-reference (<see cref="PdfFile"/>, <see cref="PdfUpdate"/>), names and strings decoded, duplicate keys refused —
/// and compared object by object:
/// <list type="bullet">
/// <item>the trailers keep the signed version's <c>/Root</c> and encryption and a <c>/Size</c> above every number in
/// use (review R3-X04); the document information changes only its producer, creator and dates;</item>
/// <item>the catalog keeps every entry but <c>/AcroForm</c>, <c>/DSS</c> and <c>/Pages</c> (an exact copy of the page
/// tree's root is allowed); the form keeps every entry but <c>/Fields</c>, which only grow by new signature fields, and
/// <c>/SigFlags</c> (so no <c>/XFA</c> or <c>/NeedAppearances</c> is added);</item>
/// <item>a page keeps every entry but <c>/Annots</c>, which only grow by new signature widgets; an unsigned
/// signature field of the signed version may only get its value;</item>
/// <item>a new signature field or widget has only the entries of a signature field (no actions) and draws nothing:
/// it has no appearance, or a zero-size or hidden rectangle (the "sneaky signature" attack draws over the page);</item>
/// <item>a new object is never one the signed version already refers to (a dangling reference a viewer would follow),
/// never a page, a catalog or another annotation; no other object of the signed version is defined again;</item>
/// <item>the update holds exactly one signature dictionary, the one whose byte range was verified (a signature, not a
/// document time-stamp).</item>
/// </list>
/// After the bytes a signature covers only its long-term data may follow (<see cref="CheckLongTerm"/>): validation data
/// (<see cref="CheckValidationData(byte[], int, int, PdfBudget)"/>) and document time-stamps, each an update under the
/// same rules.
/// </summary>
internal static partial class PdfIncrement
{
    /// <summary>
    /// The entries of the document information a signer may write again.
    /// </summary>
    private static readonly HashSet<string> ChangingInfoKeys = new(StringComparer.Ordinal) { "Producer", "Creator", "CreationDate", "ModDate" };

    /// <summary>
    /// The annotation subtypes other than a widget: each draws over the page.
    /// </summary>
    private static readonly HashSet<string> DrawingAnnotations = new(StringComparer.Ordinal)
    {
        "Text", "Link", "FreeText", "Line", "Square", "Circle", "Polygon", "PolyLine", "Highlight", "Underline",
        "Squiggly", "StrikeOut", "Stamp", "Caret", "Ink", "Popup", "FileAttachment", "Sound", "Movie", "Screen",
        "PrinterMark", "TrapNet", "Watermark", "3D", "Redact", "RichMedia", "Projection",
    };

    /// <summary>
    /// The entries a new signature field or its widget may have (ISO 32000-2 §12.5.2, §12.7.4, §12.7.5.5): no actions
    /// (<c>/A</c>, <c>/AA</c>), no optional content.
    /// </summary>
    private static readonly HashSet<string> FieldKeys = new(StringComparer.Ordinal)
    {
        "Type", "Subtype", "FT", "T", "TU", "TM", "V", "Ff", "Rect", "P", "F", "Border", "BS", "M", "NM", "Parent", "Kids",
        "Lock", "SV", "StructParent", "Contents", "DA", "AP", "MK", "C",
    };

    /// <summary>
    /// The entries that make a widget draw something: its appearance streams, appearance characteristics, colour and
    /// border style.
    /// </summary>
    private static readonly string[] DrawingKeys = ["AP", "MK", "C", "BS"];

    /// <summary>
    /// Checks the update that follows the signed version, with the server's limits.
    /// </summary>
    /// <param name="pdf">The whole signed file.</param>
    /// <param name="basisLength">The length of the signed version the update follows.</param>
    /// <param name="signature">The byte range the server verifies, or <see langword="null"/> to check only that there is one signature.</param>
    /// <returns>The verdict.</returns>
    public static PdfCheck CheckUpdate(byte[] pdf, int basisLength, PdfByteRange? signature = null)
        => CheckUpdate(pdf, basisLength, pdf?.Length ?? 0, signature, new PdfBudget(PdfLimits.Default));

    /// <summary>
    /// Checks the update that follows the signed version up to a point (the end of the bytes the new signature covers:
    /// what follows is checked by <see cref="CheckLongTerm"/>).
    /// </summary>
    /// <param name="pdf">The whole signed file.</param>
    /// <param name="basisLength">The length of the signed version the update follows.</param>
    /// <param name="end">Where the update ends.</param>
    /// <param name="signature">The byte range the server verifies, or <see langword="null"/> to check only that there is one signature.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The verdict.</returns>
    public static PdfCheck CheckUpdate(byte[] pdf, int basisLength, int end, PdfByteRange? signature, PdfBudget budget)
        => Run(pdf, basisLength, end, budget, change => IsHarmless(change, signature, timeStamp: false));

    /// <summary>
    /// Checks what follows the bytes a signature covers, with the server's limits.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="signedLength">Where the bytes the newest signature covers end.</param>
    /// <returns>The verdict.</returns>
    public static PdfCheck CheckValidationData(byte[] pdf, int signedLength)
        => CheckValidationData(pdf, signedLength, pdf?.Length ?? 0, new PdfBudget(PdfLimits.Default));

    /// <summary>
    /// Checks the long-term part that follows the bytes the new signature covers (PAdES B-LT and B-LTA, ETSI EN 319
    /// 142-1 §5.4–5.5): validation data (<see cref="CheckValidationData(byte[], int, int, PdfBudget)"/>) and document
    /// time-stamps, each an update checked like the signature's own (<see cref="CheckUpdate(byte[], int, int, PdfByteRange?, PdfBudget)"/>:
    /// only its dictionary with an invisible field and widget, nothing the document shows) whose dictionary is a
    /// document time-stamp (<c>/Type /DocTimeStamp</c>, <c>/SubFilter /ETSI.RFC3161</c>) and whose byte range covers
    /// everything before it to the end of its update. Each time-stamp starts the next part. Another signature there is a
    /// second signer. What follows the signed bytes is read once to the end of the file (<see cref="PdfUpdate"/>): every
    /// byte belongs to a revision a viewer reaches from the last <c>startxref</c> it takes, and no comment hides another
    /// (review R6-V01).
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="signedLength">Where the bytes the new signature covers end.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The verdict, the part it is about and the byte ranges of the document time-stamps (the caller verifies their tokens).</returns>
    public static (PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfByteRange> Stamps) CheckLongTerm(byte[] pdf, int signedLength, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(budget);
        var stamps = new List<PdfByteRange>();
        for (var at = signedLength; at < pdf.Length;)
        {
            // Everything after the part's start is read once, to the end of the file: the revisions a viewer reaches
            // from the last startxref (review R6-V01). The validation data before the next time-stamp (all of it when
            // there is none) is judged on this very reading.
            PdfFile before;
            PdfUpdate rest;
            PdfUpdate.Revision? stamped;
            try
            {
                before = PdfFile.Read(pdf, at, budget);
                rest = PdfUpdate.Read(pdf, at, pdf.Length, before, budget);
                stamped = rest.Revisions.FirstOrDefault(static r => r.Objects.Any(static o => IsSignatureDictionary(o.Value)));
            }
            catch (PdfStructureException exception)
            {
                return (exception.TooComplex ? PdfCheck.TooComplex : PdfCheck.Malformed, PdfPart.ValidationData, stamps);
            }

            if (stamped is null || stamped.Start > at)
            {
                var data = Judge(() => IsValidationData(new Change(before, stamped is null ? rest : rest.Before(stamped), budget)));
                if (stamped is null || data != PdfCheck.Accepted)
                {
                    return (data, PdfPart.ValidationData, stamps);
                }
            }

            var dictionary = stamped.Objects.First(static o => IsSignatureDictionary(o.Value)).Value;
            if (!ClaimsTimeStamp(dictionary))
            {
                return (PdfCheck.Changed, PdfPart.Signers, stamps);
            }

            if (!IsDocumentTimeStamp(dictionary) || RangeOf(dictionary) is not { } range || range.End <= stamped.Start || range.End > pdf.Length)
            {
                return (PdfCheck.Changed, PdfPart.TimeStamp, stamps);
            }

            // Each time-stamp is a part read again from the start: their number is bounded (review R3-Q05).
            if (stamps.Count >= budget.Limits.MaxDocumentTimeStamps)
            {
                return (PdfCheck.TooComplex, PdfPart.TimeStamp, stamps);
            }

            var verdict = Run(pdf, stamped.Start, range.End, budget, change => IsHarmless(change, range, timeStamp: true));
            if (verdict != PdfCheck.Accepted)
            {
                return (verdict, PdfPart.TimeStamp, stamps);
            }

            stamps.Add(range);
            at = range.End;
        }

        return (PdfCheck.Accepted, PdfPart.ValidationData, stamps);
    }

    /// <summary>
    /// Checks what follows the bytes a signature covers: only the validation data a signer adds after signing (PAdES
    /// B-LT: the document security store with the certificates and revocation answers, ETSI EN 319 142-1 §5.4). The
    /// updates may write the catalog again with nothing changed but its <c>/DSS</c> and the document information with
    /// other producer and dates, and add new objects that are no page, annotation, field or signature and that the
    /// store reaches (or the new information, or the update's cross-reference and object streams): nothing a page shows
    /// refers to them (review R3-X01).
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="signedLength">Where the bytes the newest signature covers end.</param>
    /// <param name="end">Where the validation data end (the file's length, or the start of a document time-stamp's update).</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The verdict.</returns>
    public static PdfCheck CheckValidationData(byte[] pdf, int signedLength, int end, PdfBudget budget)
        => Run(pdf, signedLength, end, budget, IsValidationData);

    /// <summary>
    /// Reads the signed version and the update and applies a rule to them.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="boundary">Where the signed version ends.</param>
    /// <param name="end">Where the update ends.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="rule">The rule.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck Run(byte[] pdf, int boundary, int end, PdfBudget budget, Func<Change, bool> rule)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(budget);
        if (boundary <= 0 || boundary >= end || end > pdf.Length)
        {
            return PdfCheck.Malformed;
        }

        return Judge(() =>
        {
            var before = PdfFile.Read(pdf, boundary, budget);
            var update = PdfUpdate.Read(pdf, boundary, end, before, budget);
            return rule(new Change(before, update, budget));
        });
    }

    /// <summary>
    /// Turns a decision into a verdict: a structure the reading cannot read is malformed or too complex.
    /// </summary>
    /// <param name="decide">Reads what it needs and tells whether the rules accept it.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck Judge(Func<bool> decide)
    {
        try
        {
            return decide() ? PdfCheck.Accepted : PdfCheck.Changed;
        }
        catch (PdfStructureException exception)
        {
            return exception.TooComplex ? PdfCheck.TooComplex : PdfCheck.Malformed;
        }
    }

    /// <summary>
    /// The rules of the update that adds a signature.
    /// </summary>
    /// <param name="change">The signed version and the update.</param>
    /// <param name="signature">The byte range the server verifies, or null.</param>
    /// <param name="timeStamp">Whether the update adds a document time-stamp rather than a signature.</param>
    /// <returns>Whether the update changes nothing the signed version shows.</returns>
    private static bool IsHarmless(Change change, PdfByteRange? signature, bool timeStamp)
    {
        if (!TrailersKeep(change))
        {
            return false;
        }

        var signatures = 0;
        foreach (var defined in change.Update.Objects)
        {
            if (IsSignatureDictionary(defined.Value)
                && (++signatures > 1 || !IsTheSignature(defined, signature)
                    || (timeStamp ? !IsDocumentTimeStamp(defined.Value) : ClaimsTimeStamp(defined.Value))))
            {
                return false;
            }

            var allowed = change.Before.EverUsed(defined.Number)
                ? IsAllowedRedefinition(change, defined, validationData: false)
                : IsAllowedNewObject(change, defined, validationData: false);
            if (!allowed)
            {
                return false;
            }
        }

        if (signatures != 1)
        {
            return false;
        }

        change.Before.CheckObjects();
        return true;
    }

    /// <summary>
    /// The rules of the validation data after the signed bytes: the catalog only with another <c>/DSS</c>, the document
    /// information only with other producer, creator and dates, and every new object a part of the document security
    /// store (review R3-X01: <see cref="Change.ValidationDataObjects"/>), the new document information or the update's
    /// own cross-reference and object streams — nothing a page, its resources or an annotation could show.
    /// </summary>
    /// <param name="change">The signed bytes and what follows them.</param>
    /// <returns>Whether it is validation data only.</returns>
    private static bool IsValidationData(Change change)
    {
        if (!TrailersKeep(change))
        {
            return false;
        }

        var store = change.ValidationDataObjects();
        var accepted = change.Update.Objects.All(defined => change.Before.EverUsed(defined.Number)
            ? IsAllowedRedefinition(change, defined, validationData: true)
            : store.Contains(defined.Number) && IsAllowedNewObject(change, defined, validationData: true));
        if (accepted)
        {
            change.Before.CheckObjects();
        }

        return accepted;
    }

    /// <summary>
    /// Checks the trailers of the update: the same root and encryption; the document information the same or a new
    /// one that changes only what <see cref="IsAllowedInfo"/> allows; and a <c>/Size</c> that keeps every object of the
    /// file (review R3-X04).
    /// <para>
    /// ISO 32000-2 §7.5.5 makes <c>/Size</c> one more than the highest number of the whole file, and a reader ignores an
    /// entry whose number is not below it: PDFium drops every object from the newest trailer's <c>/Size</c> on. So each
    /// revision's <c>/Size</c> is a direct integer, never smaller than the signed version's (its sections stay part of
    /// the file), and above every number in use after that revision — the signed version's and the update's —, so an
    /// update neither hides an object the signed version shows nor defines one a reader ignores. And when the signed
    /// version names a <c>/Size</c>, every object it uses lies below it: one beyond, which PDFium leaves out of the
    /// signed version, would appear once an update's <c>/Size</c> covers it.
    /// </para>
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>Whether they keep it.</returns>
    private static bool TrailersKeep(Change change)
    {
        var was = change.Before.Trailer;
        long signedSize = 0;
        if (was["Size"] is { } given && (!given.TryInteger(out signedSize) || signedSize <= change.Before.HighestInUse))
        {
            return false;
        }

        long highest = change.Before.HighestInUse;
        foreach (var revision in change.Update.Revisions)
        {
            var trailer = revision.Section!.Trailer;
            foreach (var defined in revision.Objects)
            {
                highest = Math.Max(highest, defined.Number);
            }

            if (trailer["Size"] is not { } size || !size.TryInteger(out var entries) || entries < signedSize || entries <= highest)
            {
                return false;
            }

            if (!PdfValue.Same(trailer["Root"], was["Root"], change.Budget) || !PdfValue.Same(trailer["Encrypt"], was["Encrypt"], change.Budget))
            {
                return false;
            }

            if (trailer["Info"] is { } info && !PdfValue.Same(info, was["Info"], change.Budget)
                && !(NamesNothing(change, info) && (was["Info"] is not { } former || NamesNothing(change, former)))
                && !(info.IsReference && change.IsNew(info.ObjectNumber) && IsAllowedInfo(change.Before.Resolve(was["Info"]), change.Update.Newest(info.ObjectNumber)!, change.Budget)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tells whether a trailer's <c>/Info</c> names an object nobody wrote: a reference to a number the signed version
    /// never used and the update does not define, which is the null object for every viewer under any generation. The
    /// IIT library writes such a trailer when the file it signs has no document information: <c>/Info N 0 R</c> with
    /// the signed version's <c>/Size</c> as the number, then <c>/Info N 1 R</c> with the validation data, and the
    /// information itself under another number nothing refers to. It is accepted only while the signed version has no
    /// information either, so no information is lost; and the number stays unwritten, since a later update that
    /// defines it defines an object the file already refers to (<see cref="IsAllowedNewObject"/>).
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="info">The trailer's <c>/Info</c>.</param>
    /// <returns>Whether it names nothing.</returns>
    private static bool NamesNothing(Change change, PdfValue info)
        => info.IsReference && !change.Before.EverUsed(info.ObjectNumber) && change.Update.Newest(info.ObjectNumber) is null;

    /// <summary>
    /// Decides whether an object of the signed version may be defined again: one in use, or one a section of the
    /// signed version freed (review R3-X01: PDFium keeps that object, so its new definition is compared with its last
    /// one, never taken for a new object).
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="defined">The new definition.</param>
    /// <param name="validationData">Whether only validation data may follow.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedRedefinition(Change change, PdfObject defined, bool validationData)
    {
        var number = defined.Number;
        var was = change.Before.LastDefinition(number)!;
        if (IsSignatureDictionary(defined.Value))
        {
            return false;
        }

        if (number == change.RootNumber)
        {
            return IsAllowedCatalog(change, defined, validationData);
        }

        if (number == change.InfoNumber)
        {
            return IsAllowedInfo(was.Value, defined, change.Budget);
        }

        if (validationData || was.IsStream != defined.IsStream)
        {
            return false;
        }

        // The form, its list of fields, the metadata and a page's list of annotations, each only where nothing else
        // of the signed version refers to it.
        if (number == change.FormNumber)
        {
            return IsAllowedForm(change, was.Value, defined.Value);
        }

        if (number == change.FieldsNumber)
        {
            return change.Before.ReferenceCount(number) == 1 && GrowsBy(was.Value, defined.Value, change.IsNewSignatureField, change.Budget);
        }

        if (number == change.MetadataNumber)
        {
            // The stream's dictionary keeps every entry but how its data is written (review R3-V05: no /Metadata of the
            // metadata, no other subtype), and the XMP only its dates, tool, producer and instance.
            return was.IsStream && was.Type == "Metadata" && defined.Type == "Metadata" && change.Before.ReferenceCount(number) == 1
                && SameExcept(defined.Value, was.Value, ["Length", "Filter", "DecodeParms"], change.Budget)
                && PdfMetadata.ChangesOnlyDates(change.Before.Decode(was), change.Before.Decode(defined), change.Budget);
        }

        if (was.IsStream)
        {
            return false;
        }

        if (was.Type == "Page")
        {
            return IsAllowedPage(change, was.Value, defined.Value);
        }

        if (was.Value.IsArray && change.IsAnnotationList(number))
        {
            return change.Before.ReferenceCount(number) == 1 && GrowsBy(was.Value, defined.Value, change.IsNewSignatureWidget, change.Budget);
        }

        return IsSigning(change, was.Value, defined.Value);
    }

    /// <summary>
    /// Decides whether a new object is allowed.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="defined">The object.</param>
    /// <param name="validationData">Whether only validation data may follow.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedNewObject(Change change, PdfObject defined, bool validationData)
    {
        // The signed version refers to it already: a viewer follows that reference to what the update defines.
        if (change.Before.IsReferenced(defined.Number))
        {
            return false;
        }

        var value = defined.Value;
        var type = defined.Type;
        if (IsSignatureDictionary(value))
        {
            return !validationData;
        }

        if (type is "Catalog" or "Page")
        {
            return false;
        }

        if (type == "Pages")
        {
            // Some signers write the catalog again with an exact copy of the root of the page tree.
            return !validationData && !defined.IsStream && PdfValue.Same(value, change.PageRoot, change.Budget);
        }

        if (!defined.IsStream && value.NameAt("Subtype") is { } subtype && DrawingAnnotations.Contains(subtype))
        {
            return false;
        }

        if (type == "Annot" || IsFieldOrWidget(value))
        {
            return !validationData && change.IsNewSignatureFieldOrWidget(defined);
        }

        return true;
    }

    /// <summary>
    /// Checks the catalog written again: every entry the same but the document security store and, with a signature,
    /// the form and a copy of the page tree's root.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="defined">The new catalog.</param>
    /// <param name="validationData">Whether only the store may change.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedCatalog(Change change, PdfObject defined, bool validationData)
    {
        var now = defined.Value;
        var was = change.Catalog;
        string[] changing = validationData ? ["DSS"] : ["DSS", "AcroForm", "Pages"];
        if (defined.IsStream || !now.IsDictionary || !SameExcept(now, was, changing, change.Budget))
        {
            return false;
        }

        if (validationData)
        {
            return true;
        }

        if (!PdfValue.Same(now["Pages"], was["Pages"], change.Budget)
            && !(now["Pages"] is { IsReference: true } copy && change.IsNew(copy.ObjectNumber) && PdfValue.Same(change.Resolve(copy), change.PageRoot, change.Budget)))
        {
            return false;
        }

        var form = now["AcroForm"];
        if (PdfValue.Same(form, was["AcroForm"], change.Budget))
        {
            return true;
        }

        return form is not null && (!form.IsReference || change.IsNew(form.ObjectNumber))
            && IsAllowedForm(change, change.Before.Resolve(was["AcroForm"]), change.Resolve(form));
    }

    /// <summary>
    /// Checks the form: every entry the same (no <c>/XFA</c>, no <c>/NeedAppearances</c> added) but the signature flags
    /// and the fields, which only grow by new signature fields.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="was">The signed version's form, or null.</param>
    /// <param name="now">The new form.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedForm(Change change, PdfValue? was, PdfValue? now)
    {
        var before = was is { IsDictionary: true } ? was : PdfValue.DictionaryOf([]);
        if (now is not { IsDictionary: true } || !SameExcept(now, before, ["Fields", "SigFlags"], change.Budget)
            || (now["SigFlags"] is { } flags && !flags.TryInteger(out _)))
        {
            return false;
        }

        return GrowsBy(change.Before.Resolve(before["Fields"]), change.Resolve(now["Fields"]), change.IsNewSignatureField, change.Budget);
    }

    /// <summary>
    /// Checks a page written again: every entry the same but the annotations, which only grow by signature widgets.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="was">The signed version's page.</param>
    /// <param name="now">The new page.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedPage(Change change, PdfValue was, PdfValue now)
        => now.IsDictionary && SameExcept(now, was, ["Annots"], change.Budget)
            && GrowsBy(change.Before.Resolve(was["Annots"]), change.Resolve(now["Annots"]), change.IsNewSignatureWidget, change.Budget);

    /// <summary>
    /// Checks the document information written again: only its producer, creator and dates change, as strings.
    /// </summary>
    /// <param name="was">The signed version's information, or null.</param>
    /// <param name="defined">The new information.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsAllowedInfo(PdfValue? was, PdfObject defined, PdfBudget budget)
    {
        var now = defined.Value;
        var before = was is { IsDictionary: true } ? was : PdfValue.DictionaryOf([]);
        return !defined.IsStream && now.IsDictionary
            && Keys(now, before, budget).All(key => ChangingInfoKeys.Contains(key)
                ? now[key] is null or { Kind: PdfValueKind.String }
                : PdfValue.Same(now[key], before[key], budget));
    }

    /// <summary>
    /// Tells whether an object is a copy of the document information and nothing else: a dictionary, no stream, whose
    /// every entry is a producer, creator or date given as a string (review R3-X01: such an object, when nothing refers
    /// to it, is the one the IIT library writes beside its validation data).
    /// </summary>
    /// <param name="defined">The object.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsInformationCopy(PdfObject defined)
        => !defined.IsStream && defined.Value.IsDictionary
            && defined.Value.Entries.All(entry => ChangingInfoKeys.Contains(entry.Key) && entry.Value is { Kind: PdfValueKind.String });

    /// <summary>
    /// Checks an unsigned signature field of the signed version that is signed now: only its value is added, a new
    /// signature dictionary.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="was">The signed version's definition.</param>
    /// <param name="now">The new definition.</param>
    /// <returns>Whether it is allowed.</returns>
    private static bool IsSigning(Change change, PdfValue was, PdfValue now)
        => was.IsDictionary && was.NameAt("FT") == "Sig" && was["V"] is null
            && now.IsDictionary && SameExcept(now, was, ["V"], change.Budget)
            && now["V"] is { IsReference: true } signature && change.IsNew(signature.ObjectNumber) && IsSignatureDictionary(change.Resolve(signature));

    /// <summary>
    /// Checks that a list (of fields or annotations) keeps every reference it had and adds only references to new
    /// objects the rule accepts.
    /// </summary>
    /// <param name="was">The signed version's list, or null when there was none.</param>
    /// <param name="now">The new list, or null when there is none.</param>
    /// <param name="accepts">Accepts an added object by its number.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether it does.</returns>
    private static bool GrowsBy(PdfValue? was, PdfValue? now, Func<PdfValue, bool> accepts, PdfBudget budget)
    {
        if (References(was, budget) is not { } before || References(now, budget) is not { } after || !before.IsSubsetOf(after))
        {
            return false;
        }

        foreach (var added in after.Except(before))
        {
            if (!accepts(PdfValue.ReferenceTo(added.Number, added.Generation)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Reads the references of a list.
    /// </summary>
    /// <param name="list">The list: an array of references, null or absent (empty).</param>
    /// <param name="budget">The budget of the check: every item counts (review R3-W02).</param>
    /// <returns>The references, or <see langword="null"/> when it is no such list.</returns>
    private static HashSet<(int Number, int Generation)>? References(PdfValue? list, PdfBudget budget)
    {
        if (list is null or { Kind: PdfValueKind.Null })
        {
            return [];
        }

        if (!list.IsArray)
        {
            return null;
        }

        var references = new HashSet<(int Number, int Generation)>(list.Items.Count);
        foreach (var item in list.Items)
        {
            budget.Step();
            if (!item.IsReference)
            {
                return null;
            }

            references.Add((item.ObjectNumber, item.Generation));
        }

        return references;
    }

    /// <summary>
    /// Compares two dictionaries entry by entry, but for some keys.
    /// </summary>
    /// <param name="now">One dictionary.</param>
    /// <param name="was">The other.</param>
    /// <param name="except">The keys left out.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>Whether every other entry is the same (or absent in both).</returns>
    private static bool SameExcept(PdfValue now, PdfValue was, string[] except, PdfBudget budget)
        => Keys(now, was, budget).All(key => except.Contains(key, StringComparer.Ordinal) || PdfValue.Same(now[key], was[key], budget));

    /// <summary>
    /// The keys of two dictionaries, each once, every key counted against the budget of the check (review R3-W02: the
    /// rules compare the dictionaries of every revision, so a large one compared again and again spends the deadline).
    /// </summary>
    /// <param name="now">One dictionary.</param>
    /// <param name="was">The other.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The keys.</returns>
    private static IEnumerable<string> Keys(PdfValue now, PdfValue was, PdfBudget budget)
    {
        foreach (var key in now.Entries.Keys.Union(was.Entries.Keys))
        {
            budget.Step();
            yield return key;
        }
    }

    /// <summary>
    /// Tells whether a value is a signature dictionary (a signature or a document time-stamp).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsSignatureDictionary(PdfValue? value)
        => value is { IsDictionary: true } && (value["ByteRange"] is not null || value.NameAt("Type") is "Sig" or "DocTimeStamp");

    /// <summary>
    /// Tells whether a signature dictionary says it is a document time-stamp (its type or its sub-filter).
    /// </summary>
    /// <param name="value">The signature dictionary.</param>
    /// <returns>Whether it does.</returns>
    private static bool ClaimsTimeStamp(PdfValue value)
        => value.NameAt("Type") == "DocTimeStamp" || value.NameAt("SubFilter") == "ETSI.RFC3161";

    /// <summary>
    /// Tells whether a signature dictionary is a document time-stamp (ISO 32000-2 §12.8.5): the sub-filter
    /// <c>/ETSI.RFC3161</c> (its <c>/Contents</c> an RFC 3161 token) and the type <c>/DocTimeStamp</c> or none.
    /// </summary>
    /// <param name="value">The signature dictionary.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsDocumentTimeStamp(PdfValue value)
        => value.NameAt("SubFilter") == "ETSI.RFC3161" && (value["Type"] is null || value.NameAt("Type") == "DocTimeStamp");

    /// <summary>
    /// Reads the byte range of a signature dictionary: <c>[0 a b c]</c> with a gap between the two parts.
    /// </summary>
    /// <param name="value">The signature dictionary.</param>
    /// <returns>The byte range, or <see langword="null"/> when it is no such range.</returns>
    private static PdfByteRange? RangeOf(PdfValue value)
    {
        if (value["ByteRange"] is not { IsArray: true, Items: [var a, var b, var c, var d] }
            || !a.TryInteger(out var start) || start != 0
            || !b.TryInteger(out var first) || !c.TryInteger(out var second) || !d.TryInteger(out var rest)
            || first <= 0 || second <= first || second > int.MaxValue || rest < 0 || rest > int.MaxValue - second)
        {
            return null;
        }

        return new PdfByteRange((int)first, (int)second, (int)rest);
    }

    /// <summary>
    /// Checks that a signature dictionary is the one the server verifies: in the file itself, its <c>/ByteRange</c>
    /// the verified one and its <c>/Contents</c> exactly the bytes the range leaves out.
    /// </summary>
    /// <param name="defined">The signature dictionary.</param>
    /// <param name="signature">The verified byte range, or null.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsTheSignature(PdfObject defined, PdfByteRange? signature)
    {
        var value = defined.Value;
        if (defined.Container >= 0 || value["ByteRange"] is not { IsArray: true, Items: [var a, var b, var c, var d] }
            || value["Contents"] is not { Kind: PdfValueKind.String } contents)
        {
            return false;
        }

        if (signature is not { } range)
        {
            return true;
        }

        return a.TryInteger(out var start) && start == 0
            && b.TryInteger(out var first) && first == range.FirstLength
            && c.TryInteger(out var second) && second == range.SecondOffset
            && d.TryInteger(out var rest) && rest == range.SecondLength
            && contents.Start == range.FirstLength && contents.End == range.SecondOffset;
    }

    /// <summary>
    /// Tells whether a dictionary is a form field or a widget.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsFieldOrWidget(PdfValue value)
        => value.IsDictionary && (value["FT"] is not null || value.NameAt("Subtype") == "Widget"
            || (value["T"] is not null && (value["Kids"] is not null || value["Parent"] is not null)));

    /// <summary>
    /// Tells whether a widget draws nothing a viewer shows: a rectangle of no area, or hidden (or not shown on screen
    /// and not printed).
    /// </summary>
    /// <param name="widget">The widget.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsInvisible(PdfValue widget)
    {
        if (widget["Rect"] is { IsArray: true, Items: [var x1, var y1, var x2, var y2] }
            && x1.Kind == PdfValueKind.Number && y1.Kind == PdfValueKind.Number && x2.Kind == PdfValueKind.Number && y2.Kind == PdfValueKind.Number
            && (x1.Number == x2.Number || y1.Number == y2.Number))
        {
            return true;
        }

        const long Hidden = 2, Print = 4, NoView = 32, ToggleNoView = 256;
        return widget["F"] is { } flags && flags.TryInteger(out var f)
            && ((f & Hidden) != 0 || ((f & NoView) != 0 && (f & (Print | ToggleNoView)) == 0));
    }

    /// <summary>
    /// The signed version and the update being compared, with what the rules look up in them.
    /// </summary>
    /// <param name="before">The signed version.</param>
    /// <param name="update">The update.</param>
    /// <param name="budget">The budget of the check.</param>
    private sealed class Change(PdfFile before, PdfUpdate update, PdfBudget budget)
    {
        /// <summary>
        /// The lists of annotations of the signed version's pages, once read.
        /// </summary>
        private HashSet<int>? _annotationLists;

        /// <summary>Gets the signed version.</summary>
        public PdfFile Before => before;

        /// <summary>Gets the update.</summary>
        public PdfUpdate Update => update;

        /// <summary>Gets the budget of the check.</summary>
        public PdfBudget Budget => budget;

        /// <summary>Gets the number of the catalog.</summary>
        public int RootNumber => before.Trailer["Root"] is { IsReference: true } root
            ? root.ObjectNumber
            : throw PdfStructureException.Malformed("The trailer has no /Root.");

        /// <summary>Gets the signed version's catalog.</summary>
        public PdfValue Catalog => before.Resolve(before.Trailer["Root"]) is { IsDictionary: true } catalog
            ? catalog
            : throw PdfStructureException.Malformed("The catalog is no dictionary.");

        /// <summary>Gets the number of the document information, or -1.</summary>
        public int InfoNumber => before.Trailer["Info"] is { IsReference: true } info ? info.ObjectNumber : -1;

        /// <summary>Gets the number of the form, or -1 when it is no object of its own.</summary>
        public int FormNumber => Catalog["AcroForm"] is { IsReference: true } form ? form.ObjectNumber : -1;

        /// <summary>Gets the number of the form's list of fields, or -1 when it is no object of its own.</summary>
        public int FieldsNumber => before.Resolve(Catalog["AcroForm"]) is { IsDictionary: true } form && form["Fields"] is { IsReference: true } fields
            ? fields.ObjectNumber
            : -1;

        /// <summary>Gets the number of the document's metadata stream, or -1.</summary>
        public int MetadataNumber => Catalog["Metadata"] is { IsReference: true } metadata ? metadata.ObjectNumber : -1;

        /// <summary>Gets the root of the signed version's page tree.</summary>
        public PdfValue? PageRoot => before.Resolve(Catalog["Pages"]);

        /// <summary>
        /// Tells whether the update defines a number the signed version never used (review R3-X01: a number one of its
        /// sections freed is no new one).
        /// </summary>
        /// <param name="number">The object number.</param>
        /// <returns>Whether it does.</returns>
        public bool IsNew(int number) => !before.EverUsed(number) && update.Newest(number) is not null;

        /// <summary>
        /// Follows a reference to the value it names after the update.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The value it names (the null object for a number nobody defines).</returns>
        public PdfValue? Resolve(PdfValue? value)
        {
            if (value is not { IsReference: true })
            {
                return value;
            }

            return update.Newest(value.ObjectNumber) is { } found
                ? found.Generation == value.Generation ? found.Value : PdfValue.Null
                : before.Resolve(value);
        }

        /// <summary>
        /// Gets the new objects validation data may define (review R3-X01): those the document security store reaches —
        /// from the <c>/DSS</c> of any catalog the update writes, through new objects only (its certificates, OCSP
        /// answers, CRLs and <c>/VRI</c> entries) —, the new document information a trailer names (its entries are
        /// checked by <see cref="IsAllowedInfo"/>) and the update's own cross-reference and object streams. Validation
        /// data change nothing else, so no other object refers to these: no page, resource or annotation shows them, and
        /// a new object anything else reaches — a form drawn through a changed dictionary — is refused. One more kind is
        /// allowed: a copy of the document information nothing refers to at all — no object of the update or of the
        /// signed version (its freed definitions too) and no trailer —, a dictionary of nothing but producer, creator and
        /// dates (<see cref="IsInformationCopy"/>): the IIT library writes one, <c>/CreationDate</c> and
        /// <c>/Producer</c>, beside its validation data, and no reader reaches it. Anything else nothing refers to — a
        /// form, a stream — stays refused.
        /// </summary>
        /// <returns>Their numbers.</returns>
        public HashSet<int> ValidationDataObjects()
        {
            var allowed = new HashSet<int>();
            var definitions = new Dictionary<int, List<PdfObject>>();
            var pending = new Stack<int>();
            var references = new HashSet<int>();
            var referencedByUpdate = new HashSet<int>();
            foreach (var revision in update.Revisions)
            {
                if (revision.Section!.StreamNumber >= 0)
                {
                    allowed.Add(revision.Section.StreamNumber);
                }

                if (revision.Section.Trailer["Info"] is { IsReference: true } info && IsNew(info.ObjectNumber))
                {
                    allowed.Add(info.ObjectNumber);
                }

                PdfFile.Collect(revision.Section.Trailer, referencedByUpdate);
                foreach (var defined in revision.Objects)
                {
                    budget.Step();
                    if (defined.Container >= 0)
                    {
                        allowed.Add(defined.Container);
                    }

                    if (!definitions.TryGetValue(defined.Number, out var all))
                    {
                        definitions[defined.Number] = all = [];
                    }

                    all.Add(defined);
                    PdfFile.Collect(defined.Value, referencedByUpdate);
                    if (defined.Number == RootNumber && defined.Value["DSS"] is { } store)
                    {
                        PdfFile.Collect(store, references);
                    }
                }
            }

            foreach (var (number, all) in definitions)
            {
                budget.Step();
                if (IsNew(number) && !referencedByUpdate.Contains(number) && !before.IsReferenced(number) && all.TrueForAll(IsInformationCopy))
                {
                    allowed.Add(number);
                }
            }

            foreach (var number in references)
            {
                pending.Push(number);
            }

            var reached = new HashSet<int>();
            while (pending.TryPop(out var number))
            {
                budget.Step();
                if (!IsNew(number) || !reached.Add(number))
                {
                    continue;
                }

                references.Clear();
                foreach (var defined in definitions[number])
                {
                    PdfFile.Collect(defined.Value, references);
                }

                foreach (var next in references)
                {
                    pending.Push(next);
                }
            }

            allowed.UnionWith(reached);
            return allowed;
        }

        /// <summary>
        /// Tells whether an object of the signed version is the list of annotations of one of its pages.
        /// </summary>
        /// <param name="number">The object number.</param>
        /// <returns>Whether it is.</returns>
        public bool IsAnnotationList(int number)
        {
            _annotationLists ??= ReadAnnotationLists();
            return _annotationLists.Contains(number);
        }

        /// <summary>
        /// Tells whether a reference names a new signature field.
        /// </summary>
        /// <param name="reference">The reference.</param>
        /// <returns>Whether it does.</returns>
        public bool IsNewSignatureField(PdfValue reference)
            => IsNew(reference.ObjectNumber) && update.Newest(reference.ObjectNumber) is { } field
                && field.Generation == reference.Generation && field.Value.NameAt("FT") == "Sig" && IsNewSignatureFieldOrWidget(field);

        /// <summary>
        /// Tells whether a reference names a new widget of a signature field.
        /// </summary>
        /// <param name="reference">The reference.</param>
        /// <returns>Whether it does.</returns>
        public bool IsNewSignatureWidget(PdfValue reference)
            => IsNew(reference.ObjectNumber) && update.Newest(reference.ObjectNumber) is { } widget
                && widget.Generation == reference.Generation && widget.Value.NameAt("Subtype") == "Widget" && IsNewSignatureFieldOrWidget(widget);

        /// <summary>
        /// Checks a new signature field or widget: only the entries of a signature field, a signature field itself or the
        /// widget of a new one, its value a new signature dictionary, and nothing drawn unless it is invisible.
        /// </summary>
        /// <param name="defined">The object.</param>
        /// <returns>Whether it is allowed.</returns>
        public bool IsNewSignatureFieldOrWidget(PdfObject defined)
        {
            var value = defined.Value;
            if (defined.IsStream || !value.IsDictionary || !value.Entries.Keys.All(FieldKeys.Contains)
                || (value["Type"] is not null && value.NameAt("Type") != "Annot")
                || (value["Subtype"] is not null && value.NameAt("Subtype") != "Widget"))
            {
                return false;
            }

            if (value["FT"] is null)
            {
                // A widget of a new signature field, without fields of its own.
                if (value["Kids"] is not null || value["Parent"] is not { IsReference: true } parent || !IsNew(parent.ObjectNumber)
                    || Resolve(parent)?.NameAt("FT") != "Sig")
                {
                    return false;
                }
            }
            else if (value.NameAt("FT") != "Sig"
                || (value["Kids"] is { } kids && (References(kids, budget) is not { } widgets || widgets.Any(kid => !IsNew(kid.Number)))))
            {
                return false;
            }

            if (value["V"] is { } signature
                && !(signature.IsReference && IsNew(signature.ObjectNumber) && IsSignatureDictionary(Resolve(signature))))
            {
                return false;
            }

            return !DrawingKeys.Any(key => value[key] is not null) || IsInvisible(value);
        }

        /// <summary>
        /// Reads the lists of annotations of the signed version's pages that are objects of their own, walking the page
        /// tree without recursion.
        /// </summary>
        /// <returns>Their numbers.</returns>
        private HashSet<int> ReadAnnotationLists()
        {
            var lists = new HashSet<int>();
            var visited = new HashSet<int>();
            var pending = new Stack<PdfValue>();
            if (Catalog["Pages"] is { IsReference: true } root)
            {
                pending.Push(root);
            }

            while (pending.TryPop(out var node))
            {
                budget.Step();
                if (!visited.Add(node.ObjectNumber) || before.Resolve(node) is not { IsDictionary: true } page)
                {
                    continue;
                }

                if (page["Kids"] is { IsArray: true } kids)
                {
                    foreach (var kid in kids.Items.Where(static k => k.IsReference))
                    {
                        pending.Push(kid);
                    }
                }
                else if (page["Annots"] is { IsReference: true } annotations)
                {
                    lists.Add(annotations.ObjectNumber);
                }
            }

            return lists;
        }
    }
}
