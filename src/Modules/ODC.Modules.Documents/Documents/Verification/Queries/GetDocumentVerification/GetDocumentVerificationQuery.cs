using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// Reads the verification protocol of a document: what the server established about each signature when it was received.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentVerificationQuery(Guid DocumentId) : IQuery<Result<DocumentVerificationDto>>;
