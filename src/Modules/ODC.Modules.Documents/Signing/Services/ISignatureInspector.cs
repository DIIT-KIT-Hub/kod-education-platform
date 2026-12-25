using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Reads a finished file that was signed outside the cabinet and judges every signature of it. Unlike
/// <see cref="ISignatureVerifier"/> it looks for no account behind a signature and accepts none for a document of the
/// cabinet's route: it only says what each signature is worth.
/// </summary>
internal interface ISignatureInspector
{
    /// <summary>
    /// Inspects a signed file.
    /// </summary>
    /// <param name="container">The file, with the original of a detached signature.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files it signs and its signatures with their verdicts, or why it cannot be taken.</returns>
    Task<Result<InspectedContainer>> InspectAsync(SignedContainer container, CancellationToken cancellationToken);
}
