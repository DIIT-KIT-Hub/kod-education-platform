using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// Reads where the visit of the request stands.
/// </summary>
[NoPermission("the holder of an invitation's code; the handler checks that the invitation stands")]
public sealed record GetExternalVisitQuery : IQuery<Result<ExternalVisitDto>>;
