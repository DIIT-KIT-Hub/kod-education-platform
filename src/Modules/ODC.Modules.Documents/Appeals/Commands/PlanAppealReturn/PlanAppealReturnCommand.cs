using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;

/// <summary>
/// Marks an appeal to be returned to its applicant, or takes the mark off.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Reason">Why, or <see langword="null"/> when it is not to be returned.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record PlanAppealReturnCommand(Guid Id, AppealReturnReason? Reason, int Revision) : ICommand<Result>;
