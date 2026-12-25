using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealReport;

/// <summary>
/// Counts the appeals registered within a period.
/// </summary>
/// <param name="From">The first Kyiv day of the registration.</param>
/// <param name="To">The last one.</param>
[RequirePermission(Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record GetAppealReportQuery(DateOnly From, DateOnly To) : IQuery<Result<AppealReportDto>>;
