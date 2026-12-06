using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;

/// <summary>
/// A file kept with an annulled signature: the signature itself or the version of the document it was made on.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="SignatureId">The annulled signature.</param>
/// <param name="SignedVersion">Whether to open the document version instead of the signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetAnnulledSignatureFileQuery(Guid Id, Guid SignatureId, bool SignedVersion) : IQuery<Result<DownloadableFile>>;
