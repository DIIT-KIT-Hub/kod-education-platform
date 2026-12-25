using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileYears;

/// <summary>
/// The years that have a nomenclature, the latest first.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListCaseFileYearsQuery : IQuery<IReadOnlyList<int>>;
