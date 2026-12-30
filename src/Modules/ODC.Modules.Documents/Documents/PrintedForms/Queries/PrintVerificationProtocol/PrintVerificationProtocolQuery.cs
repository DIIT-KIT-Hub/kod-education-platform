using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;

/// <summary>
/// Prints the verification protocol of a document: what the server established when it received each signature.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record PrintVerificationProtocolQuery(Guid DocumentId) : IQuery<Result<DownloadableFile>>;
