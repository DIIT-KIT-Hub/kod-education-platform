using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// How many signatures of documents the server checks at once (<c>Signing:DocumentSignatures</c>).
/// </summary>
public sealed class DocumentSignaturesOptions
{
    /// <summary>
    /// Gets or sets how many signatures of documents the whole server may hold in memory and verify at once; the others
    /// wait their turn (at most <see cref="CheckWaitSeconds"/>, then 503 <c>signing_busy</c>). Each takes up to some
    /// 105 MB: the document (25 MB), the previous signed version and the new one (40 MB each).
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentChecks { get; set; } = 6;

    /// <summary>
    /// Gets or sets how long a signature waits for its turn to be verified, in seconds.
    /// </summary>
    [Range(1, 300)]
    public int CheckWaitSeconds { get; set; } = 30;
}
