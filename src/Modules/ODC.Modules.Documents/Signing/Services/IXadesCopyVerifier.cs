using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Checks a long-term copy of a file with XAdES signatures: a standalone one, or the signatures file of an ASiC container. The signing
/// path (<see cref="ISignatureVerifier"/>) needs no guard of its own against such a copy. A standalone XAdES file is never the base
/// of another signature; in a container <see cref="XadesDocument.Inserted"/> takes only whole signatures put among the children of
/// the root, so an earlier signature with an archive time-stamp added is another file there (<c>signature_chain</c>). And no copy
/// is ever a document's signature file: it is kept apart, in a table of its own.
/// </summary>
internal interface IXadesCopyVerifier
{
    /// <summary>
    /// Checks that a copy is the stored original character for character with nothing added but validation data and one new archive
    /// time-stamp of every signature, that each signature still signs the same files, and that each new time-stamp is one of a
    /// recognised service over everything the standard names. The values of the signatures are not verified again here.
    /// </summary>
    /// <param name="evidence">The original, the copy and the files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was added and the time-stamps, or why the copy is not taken.</returns>
    Task<Result<XadesCopy>> CheckCopyAsync(XadesCopyEvidence evidence, CancellationToken cancellationToken);
}
