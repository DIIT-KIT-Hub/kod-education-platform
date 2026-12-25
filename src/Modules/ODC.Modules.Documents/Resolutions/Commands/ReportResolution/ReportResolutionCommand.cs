using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.ReportResolution;

/// <summary>
/// Reports about a part of a resolution: one's own, or that of an absent colleague one stands in for.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="UserId">Whose part.</param>
/// <param name="Text">What was done.</param>
/// <param name="Answers">The documents that answer it.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ReportResolutionCommand(Guid Id, Guid UserId, string Text, IReadOnlyList<Guid> Answers, int Revision) : ICommand<Result>;
