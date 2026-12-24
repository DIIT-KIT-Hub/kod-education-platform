using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;

/// <summary>
/// Creates the public verification code of a document, or returns the one it has.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record CreateVerificationCodeCommand(Guid DocumentId) : ICommand<Result<DocumentVerificationCodeDto>>;
