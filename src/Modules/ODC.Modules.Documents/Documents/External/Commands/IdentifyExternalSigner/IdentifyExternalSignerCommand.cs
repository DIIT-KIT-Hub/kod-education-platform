using ODC.Modules.Documents.Documents.External.Services;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;

/// <summary>
/// Checks the signed statement of the holder of a code: only the key of the invited person opens the document.
/// </summary>
/// <param name="Challenge">The token of the statement.</param>
/// <param name="Signature">The signature with the statement inside (CAdES in base64).</param>
[NoPermission("the holder of an invitation's code; the handler checks that the invitation stands and whose key signed")]
public sealed record IdentifyExternalSignerCommand(string Challenge, string Signature) : ICommand<Result<ExternalSession>>;
