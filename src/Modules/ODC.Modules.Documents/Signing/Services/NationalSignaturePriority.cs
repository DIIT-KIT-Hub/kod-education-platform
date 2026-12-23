namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Whose turn comes first at the verifier of the national algorithms, which checks one signature at a time: a signer
/// of a document waits for it (their turn to sign is held), a signature kept for its signer can wait.
/// </summary>
internal enum NationalSignaturePriority
{
    /// <summary>
    /// A signature of a document: goes before every waiting signature of <see cref="Low"/>.
    /// </summary>
    High = 0,

    /// <summary>
    /// A signature the file signing tool keeps: takes the verifier only while no signature of a document waits for it,
    /// one step at a time (the check, then the status at the CA), and gives up sooner when it is busy.
    /// </summary>
    Low = 1,
}
