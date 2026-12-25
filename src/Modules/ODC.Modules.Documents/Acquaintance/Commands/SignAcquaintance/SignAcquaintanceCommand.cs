using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Commands.SignAcquaintance;

/// <summary>
/// Acknowledges a document with a qualified signature of the statement the cabinet wrote.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="Token">The token of the statement.</param>
/// <param name="Signature">The base64 of the enveloped CAdES signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record SignAcquaintanceCommand(Guid DocumentId, Guid RoundId, string Token, string Signature) : ICommand<Result>;
