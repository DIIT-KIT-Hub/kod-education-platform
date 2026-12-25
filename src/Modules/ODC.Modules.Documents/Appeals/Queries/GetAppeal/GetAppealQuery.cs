using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppeal;

/// <summary>
/// Reads one appeal.
/// </summary>
/// <param name="Id">The appeal.</param>
[RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record GetAppealQuery(Guid Id) : IQuery<Result<AppealDto>>;
