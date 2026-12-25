using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;

/// <summary>
/// Reads what the author of a resolution signed.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="SignatureId">The signature.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetResolutionSignatureQuery(Guid Id, Guid SignatureId) : IQuery<Result<ResolutionSignatureDetailsDto>>;
