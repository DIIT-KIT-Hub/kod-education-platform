using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;

/// <summary>
/// Extends the deadline of an appeal, once the applicant was told of it.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="DueOn">The new last day.</param>
/// <param name="Reason">Why.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ExtendAppealCommand(Guid Id, DateOnly DueOn, string Reason, DateOnly InformedOn, int Revision) : ICommand<Result>;
