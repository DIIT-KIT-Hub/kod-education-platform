using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// Binds the person's taxpayer number (РНОКПП) to their account with a signature of the cabinet's challenge made with
/// their key (review R2-V01).
/// </summary>
/// <param name="Challenge">The challenge's token.</param>
/// <param name="Signature">The base64 of the enveloped CAdES signature of the challenge's data.</param>
[NoPermission("The person's own account: the challenge must be theirs, and the key's certificate must carry the number of their account.")]
public sealed record ConfirmTaxNumberCommand(string Challenge, string Signature) : ICommand<Result>;
