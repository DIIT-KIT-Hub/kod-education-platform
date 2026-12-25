namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Runs the server's checks of a signed PDF's structure (<see cref="PdfIncrement"/>) with bounded concurrency and one
/// budget per check (review R3-T02): at most <see cref="PdfLimits.Concurrency"/> PDFs are read at once, a check waits at
/// most <see cref="PdfLimits.QueueWait"/> for its turn (then the server answers "busy") and works at most
/// <see cref="PdfLimits.Deadline"/>, so a burst of hostile PDFs never takes every thread of the server.
/// </summary>
/// <param name="limits">The limits.</param>
/// <param name="gate">Bounds how many checks run at once (a test holds it to see a busy server).</param>
internal sealed class PdfInspection(PdfLimits limits, SemaphoreSlim gate) : IDisposable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PdfInspection"/> class with a gate of
    /// <see cref="PdfLimits.Concurrency"/> places.
    /// </summary>
    /// <param name="limits">The limits.</param>
    public PdfInspection(PdfLimits limits)
        : this(limits, new SemaphoreSlim(limits.Concurrency, limits.Concurrency))
    {
    }

    /// <summary>
    /// Checks a signed PDF: the update after the signed version adds the signature and changes nothing it shows, and
    /// what follows the bytes the signature covers is its long-term data only (validation data, document time-stamps).
    /// </summary>
    /// <param name="pdf">The whole signed file.</param>
    /// <param name="basisLength">The length of the signed version (the document or the previous signed version).</param>
    /// <param name="signature">The byte range of the new signature.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<PdfInspected> CheckAsync(byte[] pdf, int basisLength, PdfByteRange signature, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!await gate.WaitAsync(limits.QueueWait, cancellationToken))
        {
            return new PdfInspected(PdfCheck.Busy, PdfPart.Signature, [], []);
        }

        try
        {
            var budget = new PdfBudget(limits);
            if (PdfIncrement.CheckUpdate(pdf, basisLength, Math.Min(signature.End, pdf.Length), signature, budget) is var update and not PdfCheck.Accepted)
            {
                return new PdfInspected(update, PdfPart.Signature, [], []);
            }

            if (signature.End >= pdf.Length)
            {
                return new PdfInspected(PdfCheck.Accepted, PdfPart.Signature, [], []);
            }

            var (verdict, part, stamps) = PdfIncrement.CheckLongTerm(pdf, signature.End, budget);
            return new PdfInspected(verdict, part, stamps, verdict == PdfCheck.Accepted ? RevocationIn(pdf, budget) : []);
        }
        catch (PdfStructureException exception)
        {
            return new PdfInspected(exception.TooComplex ? PdfCheck.TooComplex : PdfCheck.Malformed, PdfPart.ValidationData, [], []);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Reads every signature of a finished PDF that was signed elsewhere (<see cref="PdfIncrement.CheckAll"/>).
    /// </summary>
    /// <param name="pdf">The whole file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The signatures and what the file's security store says of revocation, or why the file cannot be taken.</returns>
    public async Task<PdfMarks> InspectAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!await gate.WaitAsync(limits.QueueWait, cancellationToken))
        {
            return new PdfMarks(PdfCheck.Busy, PdfPart.Signature, [], []);
        }

        try
        {
            var budget = new PdfBudget(limits);
            var (verdict, part, marks) = PdfIncrement.CheckAll(pdf, budget);
            return new PdfMarks(verdict, part, marks, verdict == PdfCheck.Accepted && marks.Count > 0 ? RevocationIn(pdf, budget) : []);
        }
        catch (PdfStructureException exception)
        {
            return new PdfMarks(exception.TooComplex ? PdfCheck.TooComplex : PdfCheck.Malformed, PdfPart.Signature, [], []);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();

    /// <summary>
    /// The revocation data of the document security store as the newest revision of the file has it (<c>/DSS</c>: <c>/OCSPs</c>
    /// and <c>/CRLs</c>).
    /// </summary>
    /// <param name="pdf">The file.</param>
    /// <param name="budget">The budget of the check.</param>
    /// <returns>The OCSP answers and revocation lists; none without a store.</returns>
    /// <exception cref="PdfStructureException">The store cannot be read within the limits.</exception>
    private static List<byte[]> RevocationIn(byte[] pdf, PdfBudget budget)
    {
        var file = PdfFile.Read(pdf, pdf.Length, budget);
        var found = new List<byte[]>();
        if (file.Resolve(file.Resolve(file.Trailer["Root"])?["DSS"]) is not { IsDictionary: true } store)
        {
            return found;
        }

        foreach (var key in (string[])["OCSPs", "CRLs"])
        {
            foreach (var item in file.Resolve(store[key])?.Items ?? [])
            {
                if (item.IsReference && file.Get(item.ObjectNumber) is { IsStream: true } stream && stream.Generation == item.Generation)
                {
                    found.Add(file.Decode(stream));
                }
            }
        }

        return found;
    }
}
