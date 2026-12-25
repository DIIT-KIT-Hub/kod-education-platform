using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;

/// <summary>
/// Moves the last day of a resolution: who wrote it or one above it, or whoever manages the document.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="Day">The new last day, in Kyiv time.</param>
/// <param name="Reason">Why.</param>
/// <param name="Revision">The revision that was shown.</param>
/// <param name="WorkingDays">The new last day as a number of working days from today, instead of <paramref name="Day"/>.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record MoveResolutionDueCommand(Guid Id, DateOnly? Day, string Reason, int Revision, int? WorkingDays = null) : ICommand<Result>;
