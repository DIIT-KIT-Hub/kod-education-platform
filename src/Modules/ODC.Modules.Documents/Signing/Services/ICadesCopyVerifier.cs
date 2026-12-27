using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Checks a long-term copy of a CAdES file. The signing path (<see cref="ISignatureVerifier"/>) takes no such copy for the file it
/// was made of: an earlier signer must stay whole there, its unsigned attributes too.
/// </summary>
internal interface ICadesCopyVerifier
{
    /// <summary>
    /// Checks that a copy is the stored original byte for byte with nothing added but validation data and one new
    /// <c>archive-time-stamp-v3</c> of every signer, and verifies those time-stamps: that each covers everything the copy holds
    /// beside itself, its signature and its authority. The signatures of the original are not verified again.
    /// </summary>
    /// <param name="evidence">The original, the copy and the document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was added and the time-stamps, or why the copy is not taken.</returns>
    Task<Result<CadesCopy>> CheckCopyAsync(CadesCopyEvidence evidence, CancellationToken cancellationToken);
}
