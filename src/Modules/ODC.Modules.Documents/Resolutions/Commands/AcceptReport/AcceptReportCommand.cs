using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.AcceptReport;

/// <summary>
/// Accepts a report: the author of the resolution. That of the responsible person completes the resolution.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="UserId">Whose report.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record AcceptReportCommand(Guid Id, Guid UserId, int Revision) : ICommand<Result>;
