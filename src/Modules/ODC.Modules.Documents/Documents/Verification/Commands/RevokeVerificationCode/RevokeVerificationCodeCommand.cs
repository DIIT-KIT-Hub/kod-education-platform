using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;

/// <summary>
/// Revokes the public verification code of a document: the copies printed with it lead nowhere from now on.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record RevokeVerificationCodeCommand(Guid DocumentId) : ICommand<Result>;
