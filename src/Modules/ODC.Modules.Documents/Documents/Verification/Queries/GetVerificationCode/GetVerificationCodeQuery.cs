using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;

/// <summary>
/// Reads the public verification code of a document.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetVerificationCodeQuery(Guid DocumentId) : IQuery<Result<DocumentVerificationCodeDto>>;
