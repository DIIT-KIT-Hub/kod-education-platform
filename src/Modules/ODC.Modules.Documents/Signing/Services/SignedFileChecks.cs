using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which saves of the file signing tool hold their files in memory, verify and store them:
/// at most <see cref="SignedFilesOptions.ConcurrentChecks"/> at once, whatever the number of people who save, so the
/// memory the tool takes is bounded and its checks never crowd out the signing of documents (review R3-T03). A save
/// that does not get its turn within <see cref="SignedFilesOptions.CheckWaitSeconds"/> is refused for now.
/// </summary>
/// <param name="options">The signing settings.</param>
internal sealed class SignedFileChecks(IOptions<SigningOptions> options)
    : SigningLane(options.Value.SignedFiles.ConcurrentChecks, TimeSpan.FromSeconds(options.Value.SignedFiles.CheckWaitSeconds));
