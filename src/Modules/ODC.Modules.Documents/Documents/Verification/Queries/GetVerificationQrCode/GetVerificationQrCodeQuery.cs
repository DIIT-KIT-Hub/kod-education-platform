using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationQrCode;

/// <summary>
/// Draws the QR code of a document's public address.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetVerificationQrCodeQuery(Guid DocumentId) : IQuery<Result<byte[]>>;
