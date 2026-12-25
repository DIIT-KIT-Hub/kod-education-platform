using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealOptions;

/// <summary>
/// Reads what the forms and the filters of the appeals offer the user.
/// </summary>
[RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record GetAppealOptionsQuery : IQuery<Result<AppealOptionsDto>>;
