using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// The files the current user signed with the file signing tool in this organization, newest first unless
/// <see cref="PageRequest.SortBy"/> says otherwise (<c>title</c>, <c>format</c>, <c>check</c>,
/// <c>created</c>, <c>size</c>), with the space they take; <see cref="PageRequest.Search"/> finds them by the names of the signed files.
/// </summary>
[RequirePermission(Permissions.Signing.Use)]
public sealed record ListSignedFilesQuery : PageRequest, IQuery<Result<SignedFilesDto>>;
