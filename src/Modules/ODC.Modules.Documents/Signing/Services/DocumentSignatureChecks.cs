using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which the signatures of documents (and of the statements that confirm a taxpayer number)
/// are read, verified and stored: at most <see cref="DocumentSignaturesOptions.ConcurrentChecks"/> at once, since each
/// holds the document, its previous signed version and the new one in memory. A signature that does not get its turn
/// within <see cref="DocumentSignaturesOptions.CheckWaitSeconds"/> is refused for now, before anything of it is read.
/// The file signing tool has a lane of its own (<see cref="SignedFileChecks"/>), so it never keeps a document waiting.
/// </summary>
/// <param name="options">The signing settings.</param>
internal sealed class DocumentSignatureChecks(IOptions<SigningOptions> options)
    : SigningLane(options.Value.DocumentSignatures.ConcurrentChecks, TimeSpan.FromSeconds(options.Value.DocumentSignatures.CheckWaitSeconds));
