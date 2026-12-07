using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// Keeps a copy of what the file signing tool signed in the browser, when its signer chose to: the signature file and
/// the signed files. The server reads the certificate and the time from the signature itself (never from the browser)
/// and keeps only a signature it verified as the signer's; it keeps the signed files only beside a detached signature
/// and counts it all towards the person's and the organization's quota.
/// </summary>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging.</param>
/// <param name="Level">The signature level: <c>B-B</c>, <c>B-T</c>, <c>B-LT</c> or <c>B-LTA</c>.</param>
/// <param name="Signature">The signature file.</param>
/// <param name="Files">The signed files (several only in an ASiC-E container).</param>
[RequirePermission(Permissions.Signing.Use)]
public sealed record SaveSignedFileCommand(
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    FileUpload Signature,
    IReadOnlyList<FileUpload> Files) : ICommand<Result<Guid>>;
