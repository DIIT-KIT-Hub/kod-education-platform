using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.ListNonWorkingDays;

/// <summary>
/// Lists the days nobody works besides the weekends.
/// </summary>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ListNonWorkingDaysQuery : IQuery<Result<IReadOnlyList<NonWorkingDayDto>>>;
