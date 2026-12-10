namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The limits of reading XML signatures on the server (review R3-Q03): a XAdES file, the signatures file and manifest of
/// an ASiC container and an XML document an enveloped signature lies in arrive from anyone with <c>signing.use</c> or a
/// signing turn, so nothing in them may take the server's stack, memory or time. Real signatures stay far below every
/// limit; one beyond it is refused as too complex (400), never read further. The PDF reader has limits of its own
/// (<see cref="PdfLimits"/>).
/// </summary>
internal sealed record XadesLimits
{
    /// <summary>
    /// Gets the limits the server uses.
    /// </summary>
    public static XadesLimits Default { get; } = new();

    /// <summary>
    /// Gets how many characters an XML file may have beyond the signed files it may hold (an enveloping signature holds
    /// them as base64 text): the signatures, their certificates and validation data.
    /// </summary>
    public long MaxOverheadCharacters { get; init; } = 32L * 1024 * 1024;

    /// <summary>
    /// Gets how many nodes (elements, attributes, texts) one check may read in all the XML it parses.
    /// </summary>
    public long MaxNodes { get; init; } = 2_000_000;

    /// <summary>
    /// Gets how deep elements may nest (the canonicalization and the copies of a document recurse into them; real
    /// signatures nest about ten levels, the documents they lie in a few dozen).
    /// </summary>
    public int MaxDepth { get; init; } = 64;

    /// <summary>
    /// Gets how many references one signature may have (the files it signs, its signed properties, its key information).
    /// </summary>
    public int MaxReferences { get; init; } = 256;

    /// <summary>
    /// Gets how many objects (<c>ds:Object</c>) one signature may have.
    /// </summary>
    public int MaxObjects { get; init; } = 256;

    /// <summary>
    /// Gets how many certificates one signature may carry (its key information and its validation data).
    /// </summary>
    public int MaxCertificates { get; init; } = 256;

    /// <summary>
    /// Gets how many bytes all the canonicalizations of one check may produce.
    /// </summary>
    public long MaxCanonicalBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>
    /// Gets how long one stage of a check (reading the signature, verifying its digests and value) may work.
    /// </summary>
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets how many checks run at once (each is CPU work on a request's thread).
    /// </summary>
    public int Concurrency { get; init; } = Math.Max(2, Environment.ProcessorCount / 2);

    /// <summary>
    /// Gets how long a check waits for its turn before the server answers "busy".
    /// </summary>
    public TimeSpan QueueWait { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many characters an XML file of a check may have: the overhead and the signed files as base64 text.
    /// </summary>
    /// <param name="signedBytes">The bytes of the signed files.</param>
    /// <returns>The characters.</returns>
    public long MaxCharacters(long signedBytes) => MaxOverheadCharacters + (4 * ((Math.Max(0, signedBytes) + 2) / 3));
}
