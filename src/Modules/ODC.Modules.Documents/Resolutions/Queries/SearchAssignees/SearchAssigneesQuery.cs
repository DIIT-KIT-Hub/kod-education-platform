using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.SearchAssignees;

/// <summary>
/// Finds colleagues a resolution may be given to.
/// </summary>
/// <param name="Term">A part of the name, two letters at least.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record SearchAssigneesQuery(string? Term) : IQuery<Result<IReadOnlyList<UserLookupItemDto>>>;
