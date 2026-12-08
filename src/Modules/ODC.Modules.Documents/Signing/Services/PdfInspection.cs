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
    /// <returns>
    /// The verdict, the part it is about and the byte ranges of the document time-stamps after the signature (their
    /// tokens are for the caller to verify).
    /// </returns>
    public (PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfByteRange> Stamps) Check(byte[] pdf, int basisLength, PdfByteRange signature)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!gate.Wait(limits.QueueWait))
        {
            return (PdfCheck.Busy, PdfPart.Signature, []);
        }

        try
        {
            var budget = new PdfBudget(limits);
            if (PdfIncrement.CheckUpdate(pdf, basisLength, Math.Min(signature.End, pdf.Length), signature, budget) is var update and not PdfCheck.Accepted)
            {
                return (update, PdfPart.Signature, []);
            }

            return signature.End < pdf.Length ? PdfIncrement.CheckLongTerm(pdf, signature.End, budget) : (PdfCheck.Accepted, PdfPart.Signature, []);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();
}
