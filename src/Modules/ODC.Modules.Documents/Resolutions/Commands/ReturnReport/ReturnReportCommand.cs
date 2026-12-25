using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.ReturnReport;

/// <summary>
/// Returns a report with the reason: the author of the resolution.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="UserId">Whose report.</param>
/// <param name="Reason">What is missing.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ReturnReportCommand(Guid Id, Guid UserId, string Reason, int Revision) : ICommand<Result>;
