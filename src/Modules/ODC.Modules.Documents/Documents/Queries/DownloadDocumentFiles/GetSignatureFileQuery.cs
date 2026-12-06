using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// A signature file, named after the document at download time (signatures stored under older names download the
/// same way).
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="SignatureId">The signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetSignatureFileQuery(Guid Id, Guid SignatureId) : IQuery<Result<DownloadableFile>>;
