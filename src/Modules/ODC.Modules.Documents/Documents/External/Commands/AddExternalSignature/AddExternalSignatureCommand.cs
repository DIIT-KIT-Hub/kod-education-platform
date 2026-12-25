using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;

/// <summary>
/// Attaches the signature an invited person made in their browser.
/// </summary>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging.</param>
/// <param name="Level">The level the library reported.</param>
/// <param name="KeyMedia">The key storage type.</param>
/// <param name="Signature">The signature file.</param>
/// <param name="BaseSignatureId">The signature whose file the new one was added to.</param>
[NoPermission("the invited person, once their key proved who they are; the handler checks it")]
public sealed record AddExternalSignatureCommand(
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    KeyMediaType KeyMedia,
    FileUpload Signature,
    Guid? BaseSignatureId) : ICommand<Result<Guid>>;
