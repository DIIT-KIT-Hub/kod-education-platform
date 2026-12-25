using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;

/// <summary>
/// Previews the last day of a resolution given as a number of working days from today.
/// </summary>
/// <param name="WorkingDays">How many.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetResolutionDueDayQuery(int WorkingDays) : IQuery<Result<ResolutionDueDayDto>>;
