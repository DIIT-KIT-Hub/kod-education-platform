using ODC.Modules.Documents.Home.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The home page of every signed-in person: each part checks its own permission.")]
public sealed record GetDashboardQuery : IQuery<DashboardSummaryDto>;
