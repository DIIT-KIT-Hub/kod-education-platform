using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.DownloadResolutionSignature;

/// <summary>
/// Reads the signature file of a resolution, which holds the statement too.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="SignatureId">The signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DownloadResolutionSignatureQuery(Guid Id, Guid SignatureId) : IQuery<Result<DownloadableFile>>;
