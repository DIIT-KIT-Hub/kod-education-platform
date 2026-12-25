using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.SearchAppealExecutors;

/// <summary>
/// Finds colleagues an appeal may be given to.
/// </summary>
/// <param name="Term">A part of the name, two letters at least.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record SearchAppealExecutorsQuery(string? Term) : IQuery<Result<IReadOnlyList<UserLookupItemDto>>>;
