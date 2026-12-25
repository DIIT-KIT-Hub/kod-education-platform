using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;

/// <summary>
/// A case of the nomenclature.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetCaseFileQuery(Guid Id) : IQuery<Result<CaseFileDetailsDto>>;
