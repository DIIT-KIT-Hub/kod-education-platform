using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.AddSignature;

/// <summary>
/// Attaches a signature that was created in the signer's browser.
/// </summary>
/// <param name="DocumentId">The document identifier.</param>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging.</param>
/// <param name="Level">The signature level reported by the library.</param>
/// <param name="KeyMedia">The key storage type.</param>
/// <param name="Signature">The signature file.</param>
/// <param name="BaseSignatureId">The signature whose file the new one was added to (see <see cref="SigningSessionDto"/>).</param>
[RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal)]
public sealed record AddSignatureCommand(
    Guid DocumentId,
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    KeyMediaType KeyMedia,
    FileUpload Signature,
    Guid? BaseSignatureId) : ICommand<Result<Guid>>;
