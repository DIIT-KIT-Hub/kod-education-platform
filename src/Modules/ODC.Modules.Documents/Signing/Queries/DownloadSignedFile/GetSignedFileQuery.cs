using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;

/// <summary>
/// A file of the current user's signed file: the signature file, or one of the signed files kept beside it.
/// </summary>
/// <param name="Id">The signed file.</param>
/// <param name="OriginalId">The kept signed file, or <see langword="null"/> for the signature file.</param>
[RequirePermission(Permissions.Signing.Use)]
public sealed record GetSignedFileQuery(Guid Id, Guid? OriginalId) : IQuery<Result<DownloadableFile>>;
