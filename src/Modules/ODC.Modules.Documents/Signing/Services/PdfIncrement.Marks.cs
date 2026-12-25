namespace ODC.Modules.Documents.Signing.Services;

/// <content>
/// The reading of a PDF that was signed elsewhere, perhaps by several people: the same rules, applied between every two
/// signatures.
/// </content>
internal static partial class PdfIncrement
{
    /// <summary>
    /// Reads every signature and document time-stamp of a finished PDF: the values of its signature fields, each with a byte
    /// range from the first byte that leaves out exactly its own contents. What follows the last one may only be validation
    /// data. Between two of them only validation data and the next signature may stand; where something else does, everything
    /// before it is right for an earlier version of the file only (<see cref="PdfMark.ChangedLater"/>).
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The verdict, the part it is about and the marks.</returns>
    /// <exception cref="PdfStructureException">The file cannot be read within the limits.</exception>
    public static (PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfMark> Marks) CheckAll(byte[] pdf, PdfBudget budget)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(budget);
        var marks = MarksOf(PdfFile.Read(pdf, pdf.Length, budget), pdf.Length, budget);
        if (marks.Count == 0)
        {
            return (PdfCheck.Accepted, PdfPart.Signature, marks);
        }

        var end = marks[^1].Range.End;
        if (end < pdf.Length && CheckValidationData(pdf, end, pdf.Length, budget) is var tail and not PdfCheck.Accepted)
        {
            return (tail, PdfPart.ValidationData, []);
        }

        for (var i = marks.Count - 2; i >= 0; i--)
        {
            var step = CheckStep(pdf, marks[i].Range.End, marks[i + 1], budget);
            if (step == PdfCheck.TooComplex)
            {
                return (step, PdfPart.Signature, []);
            }

            if (step != PdfCheck.Accepted)
            {
                // Everything up to here signed another content than the file shows.
                for (var earlier = 0; earlier <= i; earlier++)
                {
                    marks[earlier] = marks[earlier] with { ChangedLater = true };
                }

                break;
            }
        }

        return (PdfCheck.Accepted, PdfPart.Signature, marks);
    }

    /// <summary>
    /// Checks what stands between the end of one signature and the end of the next: validation data, then the update that adds
    /// the next one and nothing the document shows.
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="from">Where the bytes the earlier one covers end.</param>
    /// <param name="next">The next signature or document time-stamp.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The verdict.</returns>
    private static PdfCheck CheckStep(byte[] pdf, int from, PdfMark next, PdfBudget budget)
    {
        int start;
        try
        {
            var before = PdfFile.Read(pdf, from, budget);
            var update = PdfUpdate.Read(pdf, from, next.Range.End, before, budget);
            if (update.Revisions.FirstOrDefault(static r => r.Objects.Any(static o => IsSignatureDictionary(o.Value))) is not { } signed)
            {
                return PdfCheck.Changed;
            }

            if (signed.Start > from && Judge(() => IsValidationData(new Change(before, update.Before(signed), budget))) is var data and not PdfCheck.Accepted)
            {
                return data;
            }

            start = signed.Start;
        }
        catch (PdfStructureException exception)
        {
            return exception.TooComplex ? PdfCheck.TooComplex : PdfCheck.Malformed;
        }

        return Run(pdf, start, next.Range.End, budget, change => IsHarmless(change, next.Range, next.IsTimeStamp));
    }

    /// <summary>
    /// Finds the values of the form's signature fields.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="length">Its length.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The marks, the one that covers least first.</returns>
    private static List<PdfMark> MarksOf(PdfFile file, int length, PdfBudget budget)
    {
        var marks = new List<PdfMark>();
        var visited = new HashSet<int>();
        var waiting = new Stack<(PdfValue Field, string? Kind)>();
        var form = file.Resolve(file.Resolve(file.Trailer["Root"])?["AcroForm"]);
        foreach (var field in file.Resolve(form?["Fields"])?.Items ?? [])
        {
            waiting.Push((field, null));
        }

        while (waiting.TryPop(out var next))
        {
            budget.Step();
            if ((next.Field.IsReference && !visited.Add(next.Field.ObjectNumber)) || file.Resolve(next.Field) is not { IsDictionary: true } field)
            {
                continue;
            }

            // The kind of a field and its value may stand on its parent.
            var kind = file.Resolve(field["FT"]) is { Kind: PdfValueKind.Name } named ? named.Name : next.Kind;
            if (kind == "Sig" && field["V"] is { } value && file.Resolve(value) is { IsDictionary: true })
            {
                if (!value.IsReference || file.Get(value.ObjectNumber) is not { } signature)
                {
                    throw PdfStructureException.Malformed("A signature is no object of its own.");
                }

                if (visited.Add(value.ObjectNumber))
                {
                    marks.Add(MarkOf(signature, length));
                }
            }

            foreach (var kid in file.Resolve(field["Kids"])?.Items ?? [])
            {
                waiting.Push((kid, kind));
            }
        }

        marks.Sort(static (a, b) => a.Range.End.CompareTo(b.Range.End));
        return marks;
    }

    /// <summary>
    /// Reads a signature dictionary of the file.
    /// </summary>
    /// <param name="signature">The dictionary.</param>
    /// <param name="length">The length of the file.</param>
    /// <returns>The mark.</returns>
    /// <exception cref="PdfStructureException">Its byte range is not one of a signature of this file.</exception>
    private static PdfMark MarkOf(PdfObject signature, int length)
    {
        var value = signature.Value;
        if (RangeOf(value) is not { } range || range.End > length || !IsTheSignature(signature, range) || (ClaimsTimeStamp(value) && !IsDocumentTimeStamp(value)))
        {
            throw PdfStructureException.Malformed("A signature does not cover the file up to its own contents.");
        }

        return new PdfMark(range, ClaimsTimeStamp(value), value.NameAt("SubFilter") is "adbe.pkcs7.detached" or "ETSI.CAdES.detached");
    }
}
