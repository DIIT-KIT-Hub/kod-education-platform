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
    /// Checks a signed PDF: what follows the bytes the signature covers is validation data only, and the update after
    /// the signed version changes nothing it shows.
    /// </summary>
    /// <param name="pdf">The whole signed file.</param>
    /// <param name="basisLength">The length of the signed version (the document or the previous signed version).</param>
    /// <param name="signature">The byte range of the new signature.</param>
    /// <returns>
    /// The verdict, and whether it is about what follows the signed bytes (validation data) rather than the update.
    /// </returns>
    public (PdfCheck Verdict, bool AfterSignedBytes) Check(byte[] pdf, int basisLength, PdfByteRange signature)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!gate.Wait(limits.QueueWait))
        {
            return (PdfCheck.Busy, false);
        }

        try
        {
            var budget = new PdfBudget(limits);
            if (signature.End < pdf.Length && PdfIncrement.CheckValidationData(pdf, signature.End, budget) is var tail and not PdfCheck.Accepted)
            {
                return (tail, true);
            }

            return (PdfIncrement.CheckUpdate(pdf, basisLength, signature, budget), false);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();
}
