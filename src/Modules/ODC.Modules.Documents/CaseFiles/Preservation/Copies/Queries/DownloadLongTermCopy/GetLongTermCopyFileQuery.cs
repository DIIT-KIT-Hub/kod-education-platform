using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.DownloadLongTermCopy;

/// <summary>
/// The long-term copy of a signature file, for whoever sees the document, like the signature file itself.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="SignatureId">The signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetLongTermCopyFileQuery(Guid Id, Guid SignatureId) : IQuery<Result<DownloadableFile>>;
