using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;

/// <summary>
/// What the current user may still keep with the file signing tool here and the limits of one save, so the browser
/// checks a copy before it sends anything (the same numbers the server enforces).
/// </summary>
[RequirePermission(Permissions.Signing.Use)]
public sealed record GetSignedFileLimitsQuery : IQuery<Result<SignedFileLimitsDto>>;
