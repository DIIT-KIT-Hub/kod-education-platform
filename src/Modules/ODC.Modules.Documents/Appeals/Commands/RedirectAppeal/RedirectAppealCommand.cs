using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// Records that an appeal was sent on to the body it belongs to, which closes it here.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Addressee">The body.</param>
/// <param name="Day">The day it was sent on.</param>
/// <param name="InformedOn">The day the applicant was told.</param>
/// <param name="Note">Why the matter is not the organization's.</param>
/// <param name="Revision">The revision that was shown.</param>
/// <param name="Time">The Kyiv time it was sent on; an urgent request needs it.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record RedirectAppealCommand(Guid Id, string Addressee, DateOnly Day, DateOnly InformedOn, string Note, int Revision, TimeOnly? Time = null) : ICommand<Result>;
