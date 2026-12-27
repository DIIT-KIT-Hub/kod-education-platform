using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;

/// <summary>
/// Records that an appeal was returned to its applicant to be corrected, which closes it here.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Reason">Why.</param>
/// <param name="Day">The day it was returned.</param>
/// <param name="Explanation">What the applicant was told.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ReturnAppealCommand(Guid Id, AppealReturnReason Reason, DateOnly Day, string Explanation, int Revision) : ICommand<Result>;
